using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiniMes.Contracts;

/// <summary>서버와 클라이언트가 함께 쓰는 JSON 규칙.</summary>
public static class MesJson
{
    public static readonly JsonSerializerOptions Options = Create();

    public static void Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.RespectNullableAnnotations = true;             // null 이 올 수 없는 값은 거부
        options.RespectRequiredConstructorParameters = true;   // 빠진 값은 거부
    }

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}
