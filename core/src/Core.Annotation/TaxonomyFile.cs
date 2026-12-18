using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Core.Annotation;

/// <summary>
/// Reads the file of a taxonomy strictly (decision 0004): JSON whose keys are all known, none repeated and none missing, and then coherent. A key written wrong is a refusal and never a
/// line ignored, since an axis that was never read cannot be told from a domain that decided to have none; nothing missing takes a default.
/// </summary>
public static class TaxonomyFile
{
    /// <summary>The options of the strict reading, built at each one: a file is read only at the start and at the creation of a domain.</summary>
    private static JsonSerializerOptions Strict => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { LeaveTheLabelToTheCoherence } },
    };

    /// <summary>The taxonomy the bytes declare, or the defects that refuse it.</summary>
    /// <param name="content">The bytes of the file.</param>
    public static TaxonomyReading Read(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(Encoding.UTF8.Preamble))
        {
            return TaxonomyReading.Refused(["o arquivo começa com a marca de ordem de bytes (BOM); grave UTF-8 sem ela"]);
        }

        Taxonomy? declared;
        try
        {
            declared = JsonSerializer.Deserialize<Taxonomy>(content, Strict);
        }
        catch (JsonException malformed)
        {
            return TaxonomyReading.Refused([$"o arquivo não é JSON no formato da taxonomia em {malformed.Path ?? "$"} (linha {malformed.LineNumber + 1}): chave desconhecida ou repetida, campo ausente ou valor de outro tipo"]);
        }

        if (declared is null)
        {
            return TaxonomyReading.Refused(["o arquivo não declara uma taxonomia"]);
        }

        var defects = TaxonomyCoherence.DefectsOf(declared);
        return defects.Count == 0 ? TaxonomyReading.Read(declared) : TaxonomyReading.Refused(defects);
    }

    /// <summary>The SHA-256 of the bytes, in lowercase hexadecimal: what tells two versions of a file apart.</summary>
    /// <param name="content">The bytes of the file.</param>
    public static string DigestOf(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    // A label left out or null goes on to the coherence, which says whose label it is; the reader would say only the place in the file.
    private static void LeaveTheLabelToTheCoherence(JsonTypeInfo type)
    {
        foreach (var label in type.Properties.Where(property => property.Name == "label"))
        {
            label.IsRequired = false;
            label.IsSetNullable = true;
        }
    }
}
