using Core.Export;
using Core.Host.Releasing;

namespace Core.Host.Tests.Releasing;

/// <summary>What the refusals that the server mends tell: each its own cause and what to do, and none to undo what is kept.</summary>
public sealed class ReleaseWordsTests
{
    [Theory]
    [InlineData(ExportRefusalKind.ShiftNotDrawn, "ainda não foi sorteado", "Reinicie o servidor")]
    [InlineData(ExportRefusalKind.ShiftLost, "está guardado, mas não abre", "Confira se os arquivos de rótulos e de épocas")]
    [InlineData(ExportRefusalKind.ShiftUnread, "A chave mestra não foi lida", "Confira o arquivo da chave")]
    [InlineData(ExportRefusalKind.VersionWithoutText, "A versão ensaio-1 da taxonomia está guardada sem o texto", "Ponha de volta o arquivo dessa versão")]
    [InlineData(ExportRefusalKind.VersionWithoutText, "que acompanha o conjunto", "Depois de exportar, volte o arquivo em uso e reinicie de novo.")]
    [InlineData(ExportRefusalKind.StepWithoutACase, "não tem caso para esta etapa da sanitização: ensaio-1.", "Avise quem mantém o programa")]
    public void RefusalSaysItsCauseAndWhatToDoAndNeverToUndoWhatIsKept(ExportRefusalKind kind, string cause, string remedy)
    {
        var words = ReleaseWords.Of(new ExportRefusal(kind) { Names = ["ensaio-1"] })!;

        Assert.Contains(cause, words, StringComparison.Ordinal);
        Assert.Contains(remedy, words, StringComparison.Ordinal);
        Assert.All(["apag", "remov", "refa", "exclu"], undoing => Assert.DoesNotContain(undoing, words, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OtherRefusalsHaveNoWordsHere() => Assert.Null(ReleaseWords.Of(new ExportRefusal(ExportRefusalKind.HeldText)));
}
