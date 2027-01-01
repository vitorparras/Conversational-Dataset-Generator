using System.Globalization;
using Core.Host.Submissions;
using Core.Persistence.Ingestion;

namespace Core.Host.Screens;

/// <summary>
/// The words of the list of batches (#608): the state of a batch, the motive of a rejection and the size of what the submission brought. A motive is a name the
/// database holds, never free text; one the screen does not know is shown as the name it is, never as an error.
/// </summary>
internal static class BatchTexts
{
    private const int Step = 1024;

    private const string UnitLetters = "KMGT";

    /// <summary>The decimal comma of Portuguese, written out: the host runs with the invariant culture alone.</summary>
    private static readonly NumberFormatInfo Portuguese = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private static readonly Dictionary<string, string> Motives = new(StringComparer.Ordinal)
    {
        { "too_large", "O arquivo passava do tamanho máximo aceito." },
        { "unknown_format", "Esta versão do sistema não lê o formato escolhido." },
        { "format_not_confirmed", "O começo do arquivo não confirmava o formato escolhido." },
        { "unreadable", "O arquivo não pôde ser lido inteiro: estava malformado ou incompleto." },
        { "no_units", "O arquivo não trazia nenhuma unidade de material." },
        { "field_missing", "Uma unidade não trazia algo que a forma escolhida exige." },
        { "field_not_allowed", "Uma unidade trazia algo que a forma escolhida não tem." },
        { "order_not_determined", "Duas mensagens tinham o mesmo instante, e nada no conteúdo dizia qual vem antes." },
        { "passage_outside_text", "Um trecho começava antes do texto, terminava depois dele ou não tinha tamanho." },
        { "conversation_thread", "A forma escolhida é uma manifestação isolada, mas o material trazia uma conversa." },
        { "authorship_by_part", "O material dava autor a uma parte de uma forma cujas partes não têm autor." },
        { "passage_splits_pair", "O limite de um trecho caía no meio de um caractere." },
        { "order_incoherent", "Uma resposta vinha antes da mensagem que ela responde, ou as respostas formavam um ciclo." },
        {
            "analysis_unavailable",
            "O serviço de análise de linguagem não respondeu, e sem a análise não há como saber o que remover. Nenhum item foi gravado. Envie o mesmo arquivo de novo quando o serviço voltar."
        },
        {
            "sanitization_failed",
            "Um passo da sanitização falhou. Nenhum item foi gravado. O registro de diagnóstico guarda o lote, a posição do item e o passo, sem texto."
        },
        {
            "submission_interrupted",
            "Envio interrompido: a gravação parou no meio, e o lote guardava só parte do material. Nenhum item dele entrará no acervo. Envie o arquivo de novo."
        },
        { "review_found_personal_data", "A revisão da amostra achou dado pessoal, credencial ou segredo e reprovou o lote. Nenhum item dele entrará no acervo." },
        { "sample_item_not_pseudonymized", "A amostra tinha item sem texto pseudonimizado, e a revisão recusou o lote. O arquivo precisa ser reenviado." },
        {
            "sample_item_withheld",
            "A amostra tinha item retido, sem texto liberado para a versão vigente do sanitizador, e a revisão recusou o lote. O arquivo precisa ser reenviado."
        },
    };

    /// <summary>The state in words with how far the submission of an open batch went.</summary>
    internal static string StateOf(BatchState state, SubmissionStanding standing) => standing switch
    {
        SubmissionStanding.Recording => "Gravando",
        SubmissionStanding.Interrupted => "Envio interrompido",
        _ => StateOf(state),
    };

    /// <summary>The state in words, as the filter says it.</summary>
    internal static string StateOf(BatchState state) => state switch
    {
        BatchState.Open => "Em curso",
        BatchState.Accepted => "Aceito",
        BatchState.Rejected => "Rejeitado",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "The state is not one a batch has."),
    };

    /// <summary>What there is to wait for or to do when the submission of a batch has not ended; none when it has.</summary>
    internal static string? AdviceOf(SubmissionStanding standing) => standing switch
    {
        SubmissionStanding.Recording => "O material ainda está sendo gravado. A amostra só se sorteia quando a gravação terminar.",
        SubmissionStanding.Interrupted => "A gravação parou no meio, e o lote guarda só parte do material. Rejeite o lote, na revisão da amostra, e envie o arquivo de novo.",
        _ => null,
    };

    /// <summary>The mark of the state, bad for a batch whose submission was interrupted.</summary>
    internal static StateMark.Tone ToneOf(BatchState state, SubmissionStanding standing) => standing == SubmissionStanding.Interrupted ? StateMark.Tone.Bad : ToneOf(state);

    /// <summary>The mark of the state, which has its own sign and border besides the colour.</summary>
    internal static StateMark.Tone ToneOf(BatchState state) => state switch
    {
        BatchState.Open => StateMark.Tone.Waiting,
        BatchState.Accepted => StateMark.Tone.Good,
        BatchState.Rejected => StateMark.Tone.Bad,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "The state is not one a batch has."),
    };

    /// <summary>
    /// Why the batch was rejected, in words. The motives are the codes the submission writes (#75), the refusals of the gate and those of the conference of the form, and those the
    /// review by sample writes (#946).
    /// A motive the screen does not know is said by its name.
    /// </summary>
    internal static string MotiveOf(string motive) => Motives.TryGetValue(motive, out var said) ? said : $"Motivo registrado: {motive}.";

    /// <summary>The warning the submission recorded, in words; the batch was not refused for it. One the screen does not know is said by its name.</summary>
    internal static string WarningOf(string warning) => warning == "name_with_path"
        ? "O nome do arquivo trazia um caminho de pastas; ele foi descartado e o envio seguiu."
        : $"Aviso registrado: {warning}.";

    /// <summary>The name of the algorithm of a digest the origin informed, as a person reads it; one the screen does not know is said by its code.</summary>
    internal static string AlgorithmOf(string code) => code switch
    {
        "md5" => "MD5",
        "sha1" => "SHA-1",
        _ => code,
    };

    /// <summary>The size in the largest unit it fills, with one decimal past the bytes, as a person reads it.</summary>
    internal static string SizeOf(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        var (size, unit) = ((double)bytes, 0);
        while (size >= Step && unit < UnitLetters.Length)
        {
            (size, unit) = (size / Step, unit + 1);
        }

        return unit == 0 ? $"{bytes.ToString(Portuguese)} B" : $"{size.ToString("0.0", Portuguese)} {UnitLetters[unit - 1]}iB";
    }
}
