using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using MiniMes.Contracts;
using MiniMes.Core.Common;
using MiniMes.Core.Labels;
using MiniMes.Core.Materials;
using MiniMes.Core.Services;
using MiniMes.Core.WorkOrders;
using MiniMes.Wpf.Labels;
using MiniMes.Wpf.ViewModels;

namespace MiniMes.Wpf.Tests;

/// <summary>프린터 창 대신 쓴다. 인쇄한 라벨을 모은다.</summary>
public sealed class FakeLabelPrinter : ILabelPrinter
{
    public bool Cancel { get; set; }
    public string? Error { get; set; }
    public int Asked { get; private set; }
    public List<Label> Printed { get; } = [];

    public Action<Label>? Choose()
    {
        Asked++;
        return Cancel ? null : Error == null ? Printed.Add : _ => throw new DomainException(Error);
    }
}

/// <summary>원자재 입고와 라벨 인쇄 (EP20)</summary>
public sealed class LabelTests : IDisposable
{
    private readonly Clock _clock = new();
    private readonly TestServer _server;
    private FakeLabelPrinter Printer => _server.Printer;

    public LabelTests() => _server = new TestServer(_clock);
    public void Dispose() => _server.Dispose();

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private async Task<T> OpenAsync<T>() where T : PageViewModel
    {
        var vm = _server.Client.GetRequiredService<T>();
        await vm.LoadAsync();
        return vm;
    }

    private Task<IReadOnlyList<MaterialLot>> SavedAsync() =>
        _server.OtherTerminalAsync<MaterialService, IReadOnlyList<MaterialLot>>(s => s.GetMaterialLotsAsync(null));

    private async Task<int> IssuedAsync(string code) =>
        (await _server.OtherTerminalAsync<LabelService, IReadOnlyList<Label>>(s => s.GetAsync([code]))).Single().Issued;

    [Fact]
    public async Task 입고일을_골라_입고하고_바로_라벨을_뽑는다()
    {
        var vm = await OpenAsync<MaterialsViewModel>();
        Assert.Equal(["RM-PCB"], vm.Materials.Select(x => x.ItemCode));
        Assert.Equal(new DateTime(2026, 11, 30), vm.ReceivedOn);
        Assert.False(vm.LabelCommand.CanExecute(null));
        (vm.Material, vm.Qty, vm.ReceivedOn) = (vm.Materials[0], "500", new DateTime(2026, 11, 28));
        await vm.ReceiveCommand.ExecuteAsync();
        Assert.Equal("입고했습니다: M261130-0001 (입고일 2026-11-28)", vm.Message);
        Assert.Equal(new DateOnly(2026, 11, 28), Assert.Single(await SavedAsync()).ReceivedOn);

        Assert.Equal(new DateTime(2026, 11, 30), vm.ReceivedOn);   // 다음 입고는 다시 오늘부터
        Assert.Equal("M261130-0001", vm.Selected?.MaterialLotId);   // 방금 입고한 것이 골라져 있다
        await vm.LabelCommand.ExecuteAsync();
        Assert.Equal("라벨을 인쇄했습니다: M261130-0001", vm.Message);
        Assert.Equal(("M261130-0001", 1), (Assert.Single(Printer.Printed).Code, Printer.Printed[0].Issued));
    }

    [Fact]
    public async Task 자정을_넘긴_화면은_어제_날짜로_입고하지_않는다()
    {
        var vm = await OpenAsync<MaterialsViewModel>();
        (vm.Material, vm.Qty) = (vm.Materials[0], "500");
        _clock.Now += TimeSpan.FromHours(20);
        await _server.LoginAsync();
        await vm.ReceiveCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Contains("날짜가 바뀌었습니다", vm.Message);
        Assert.Empty(await SavedAsync());
        Assert.Equal(new DateTime(2026, 12, 1), vm.ReceivedOn);
        await vm.ReceiveCommand.ExecuteAsync();
        Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(await SavedAsync()).ReceivedOn);
    }

    [Fact]
    public async Task 프린터_창에서_취소하면_기록하지_않고_다시_뽑을_때는_사유를_묻는다()
    {
        var lot = await _server.OtherTerminalAsync<MaterialService, MaterialLot>(s => s.ReceiveAsync("RM-PCB", 10, null));
        await _server.LoginAsync("worker");   // 작업자도 라벨은 뽑을 수 있다
        var vm = await OpenAsync<MaterialsViewModel>();
        Assert.False(vm.ReceiveCommand.CanExecute(null));
        vm.Selected = vm.Lots.Single();
        Printer.Cancel = true;
        await vm.LabelCommand.ExecuteAsync();
        Assert.Equal(0, await IssuedAsync(lot.MaterialLotId));

        Printer.Cancel = false;
        await vm.LabelCommand.ExecuteAsync();
        Assert.Equal(1, await IssuedAsync(lot.MaterialLotId));
        await vm.LabelCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Contains("사유를 입력하세요", vm.Message);
        Assert.Equal(2, Printer.Asked);   // 사유가 없으면 프린터 창도 열지 않는다

        vm.LabelReason = "찢어짐";
        await vm.LabelCommand.ExecuteAsync();
        Assert.Equal($"라벨을 인쇄했습니다: {lot.MaterialLotId} (재발행 2)", vm.Message);
        Assert.Equal("", vm.LabelReason);
        Assert.Equal([1, 2], Printer.Printed.Select(x => x.Issued));
    }

    [Fact]
    public async Task Lot_화면에서_라벨을_뽑고_프린터가_고장이면_알려_준다()
    {
        var order = await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.CreateAsync("FG-100", 300));
        order = await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.ReleaseAsync(order));
        await _server.OtherTerminalAsync<WorkOrderService, WorkOrder>(s => s.StartAsync(order));
        var vm = await OpenAsync<LotsViewModel>();
        (vm.TargetOrder, vm.Qty) = (vm.OpenOrders.Single(), "20");
        await vm.CreateCommand.ExecuteAsync();

        Printer.Error = "프린터를 확인하세요";
        await vm.LabelCommand.ExecuteAsync();
        Assert.True(vm.IsError);
        Assert.Equal("프린터를 확인하세요", vm.Message);
        Assert.Equal(1, await IssuedAsync(vm.Selected!.LotId));   // 기록이 먼저라, 발행은 남아 있다

        (Printer.Error, vm.LabelReason) = (null, "인쇄 안 됨");
        await vm.LabelCommand.ExecuteAsync();
        Assert.Equal((vm.Selected.LotId, 2), (Printer.Printed.Single().Code, Printer.Printed[0].Issued));
    }

    [Fact]
    public void 그린_라벨의_QR을_읽으면_Lot_번호가_나온다()
    {
        string? read = null;
        (double Width, double Height) size = default;
        var thread = new Thread(() =>
        {
            var label = new Label("L261130-A-0001", "제품", "FG-100", "스마트 센서 모듈", [new("수량", "50 EA"), new("작업지시", "WO-261130-0001")], 2);
            var view = WindowsLabelPrinter.Draw(label, margin: 0);
            size = (view.ActualWidth / 96 * 25.4, view.ActualHeight / 96 * 25.4);   // mm
            var image = new RenderTargetBitmap((int)(view.ActualWidth * 203 / 96), (int)(view.ActualHeight * 203 / 96), 203, 203, PixelFormats.Pbgra32);   // 라벨 프린터의 해상도
            image.Render(view);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            var source = new ZXing.RGBLuminanceSource(pixels, image.PixelWidth, image.PixelHeight, ZXing.RGBLuminanceSource.BitmapFormat.BGRA32);
            read = new ZXing.QrCode.QRCodeReader().decode(new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(source)))?.Text;
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Equal("L261130-A-0001", read);
        Assert.Equal((80, 50), (Math.Round(size.Width), Math.Round(size.Height)));
    }
}
