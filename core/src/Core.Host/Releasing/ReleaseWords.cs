using Core.Export;

namespace Core.Host.Releasing;

/// <summary>The words of the refusals that whoever runs the server mends, each with what to do; none for the others.</summary>
internal static class ReleaseWords
{
    internal static string? Of(ExportRefusal refusal) => refusal.Kind switch
    {
        ExportRefusalKind.VersionWithoutText =>
            $"A versão {string.Join(", ", refusal.Names)} da taxonomia está guardada sem o texto dela, que acompanha o conjunto. "
            + "Ponha de volta o arquivo dessa versão na pasta da taxonomia e reinicie o servidor. Depois de exportar, volte o arquivo em uso e reinicie de novo.",
        ExportRefusalKind.ShiftNotDrawn =>
            "O deslocamento das datas deste domínio ainda não foi sorteado, e quem o sorteia é a partida do servidor. Reinicie o servidor e peça de novo. "
            + "Se a recusa voltar, o log da partida diz o que faltou.",
        ExportRefusalKind.ShiftLost =>
            "O deslocamento das datas deste domínio está guardado, mas não abre, e nenhum outro entra no lugar dele. "
            + "Confira se os arquivos de rótulos e de épocas da chave são os desta instalação.",
        ExportRefusalKind.ShiftUnread => "A chave mestra não foi lida, e sem ela o deslocamento das datas não abre. Confira o arquivo da chave e peça de novo.",
        ExportRefusalKind.StepWithoutACase =>
            $"O conjunto sintético, que acompanha a exportação, não tem caso para esta etapa da sanitização: {string.Join(", ", refusal.Names)}. "
            + "É um defeito desta versão do programa, e nenhuma configuração o corrige. Avise quem mantém o programa e exporte com a versão corrigida.",
        _ => null,
    };
}
