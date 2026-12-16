using System.Text.Json;
using System.Text.Json.Serialization;

namespace Orb.Core;

internal sealed class EffectStyleConverter : JsonConverter<EffectStyle>
{
    public override EffectStyle Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return EffectStyle.Auto;
        }
        var name = reader.GetString()?.ToLowerInvariant();
        return name switch
        {
            "glow" => EffectStyle.Halo,
            "pulse" => EffectStyle.Bloom,
            "comet" => EffectStyle.Streaks,
            "ripple" or "lens" or "shockwave" => EffectStyle.Liquid,
            _ => Enum.TryParse<EffectStyle>(name, true, out var style) && Enum.IsDefined(style) ? style : EffectStyle.Auto,
        };
    }

    public override void Write(Utf8JsonWriter writer, EffectStyle value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
}
