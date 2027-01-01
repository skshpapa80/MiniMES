using System.Text;
using QRCoder;

namespace MiniMes.ApiClient;

/// <summary>
/// QR 코드를 선 그리기 명령(M 이동, h 가로, v 세로, z 닫기)으로 만든다. (EP20)
/// 웹의 SVG 와 WPF 의 Path 가 같은 문법을 쓰므로 한 번 만들어 양쪽에서 그린다.
/// </summary>
public static class QrPath
{
    /// <summary>Size = 한 변의 칸 수 (둘레의 흰 여백 4칸 포함)</summary>
    public static (string Data, int Size) Create(string text)
    {
        // Q = 약 25% 가 가려져도 읽힌다. 현장의 라벨은 긁히고 더러워진다.
        using var qr = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var rows = qr.ModuleMatrix;
        var path = new StringBuilder();
        for (var y = 0; y < rows.Count; y++)
            for (var x = 0; x < rows.Count; x++)
            {
                if (!rows[y][x]) continue;
                var start = x;
                while (x < rows.Count && rows[y][x]) x++;   // 이어진 검은 칸은 한 번에
                path.Append($"M{start},{y}h{x - start}v1h-{x - start}z");
            }
        return (path.ToString(), rows.Count);
    }
}
