using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Persistence.Content;
using Core.Persistence.Tests.Content;
using Core.Platform.Keys;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Pseudonymizing;

/// <summary>The map that takes a marker back to its original is sealed under the label of its own domain: with the same master key and the same epoch, the key of another domain does not open it.</summary>
public sealed class ReversalMapKeyTests
{
    private const int Epoch = 1;

    private static readonly Gen<(DrawnConversation Conversation, int Domain, int Other)> Maps =
        from names in DrawnConversation.Names
        from conversation in DrawnConversation.Of(names)
        from domain in Gen.Int[1, 9]
        from apart in Gen.Int[1, 9]
        select (conversation, domain, domain + apart);

    [Fact]
    [Trait("Kind", "Property")]
    public void MapOfOneDomainOpensOnlyInTheCustodyOfItsOwnLabel() =>
        PropertyRunner.FromProcess().Check(Maps, generated =>
        {
            var (conversation, domain, other) = generated;
            var map = MapOf(conversation);
            using var own = SyntheticCustody.Holding(LabelOf(domain));
            using var ofTheOther = SyntheticCustody.Holding(LabelOf(other));
            var row = own.Seal(ContentColumns.Entries, domain, map);

            Assert.Equal(map, own.Content.Open(ContentColumns.Entries, domain, row.Envelope.Span, row.Key));
            Assert.All([domain, other], asked =>
                Assert.Throws<EnvelopeRefusedException>(() => ofTheOther.Content.Open(ContentColumns.Entries, asked, row.Envelope.Span, row.Key)));
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void KeyDerivedForOneDomainDoesNotUnwrapTheMapOfTheOther() =>
        PropertyRunner.FromProcess().Check(Maps, generated =>
        {
            var (conversation, domain, other) = generated;
            using var own = SyntheticCustody.Holding(LabelOf(domain));
            var wrapped = own.Seal(ContentColumns.Entries, domain, MapOf(conversation)).Key.Wrapped;

            Assert.Equal(ItemKey.Length, EnvelopeCipher.OpenWith(WrappingKeyOf(domain), LabelOf(domain), wrapped.Span).Length);
            Assert.Throws<EnvelopeRefusedException>(() => EnvelopeCipher.OpenWith(WrappingKeyOf(other), LabelOf(domain), wrapped.Span));
        });

    private static string LabelOf(int domain) => new DerivationLabel(LabelPurpose.ReversalMap, domain, 1).Text;

    /// <summary>The entries of the maps of a conversation, as text.</summary>
    private static string MapOf(DrawnConversation conversation) =>
        JsonSerializer.Serialize(new Installation(met: 0).Pseudonymize(conversation).SelectMany(message => message.Entries).Select(entry => new { entry.Marker.Text, entry.Original }));

    /// <summary>The key that wraps the keys of the maps of the domain, as whoever holds the master key and the secret of the epoch derives it.</summary>
    private static byte[] WrappingKeyOf(int domain)
    {
        var labels = DerivationLabels.Of([LabelOf(domain)]);
        using var reading = MasterKeyReading.FromBytes(SyntheticCustody.KeyBytes(), labels);
        using var key = new KeyDerivation(reading.Key!, labels).Derive(LabelOf(domain));
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, key.AsSpan().ToArray(), ItemKey.Length, SyntheticCustody.SecretOf(Epoch), Encoding.UTF8.GetBytes($"kek/{Epoch}"));
    }
}
