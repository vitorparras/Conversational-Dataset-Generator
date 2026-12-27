using System.Diagnostics;
using Core.Persistence.Ingestion;

namespace Core.Host.Screens;

/// <summary>
/// The words of the detail of a batch (#609) for each stable code the ingestion keeps: the form, the destination of a passage and the loss of an accommodation (decision 0024).
/// Every text is fixed by the code alone; one the screen does not know is said by its name, never as an error, and none carries a word of the material.
/// </summary>
internal static class BatchDetailTexts
{
    private static readonly (string Code, string Caption)[] Known =
    [
        ("remove", "Removidos"), ("pseudonymize", "Pseudonimizados"), ("preserve", "Preservados"),
    ];

    /// <summary>The three destinations of a passage detected as identifiable (#84), in the order the detail says them, with the code and the words.</summary>
    internal static IReadOnlyList<(string Code, string Caption)> Destinations => Known;

    /// <summary>What the detail says while no passage of the batch was counted by destination: the submission of this version does not yet recognize the passages.</summary>
    internal const string NotCounted = "Nenhum trecho identificável foi contado neste lote.";

    /// <summary>Why no passage was counted, folded under "Como funciona" while the counts are missing.</summary>
    internal const string CountNote = "A contagem por destino (removidos, pseudonimizados e preservados) entra quando o envio reconhecer os trechos.";

    /// <summary>The name of a form, as a heading of its count.</summary>
    internal static string FormNameOf(string code) => code switch
    {
        "conversation" => "Conversa",
        "comment" => "Comentário",
        "document" => "Documento",
        "labeled_sequence" or "labeled-sequence" => "Sequência anotada",
        _ => $"Forma {code}",
    };

    /// <summary>A form inside a sentence, with its article.</summary>
    internal static string FormOf(string code) => code switch
    {
        "conversation" => "uma conversa",
        "comment" => "um comentário",
        "document" => "um documento",
        "labeled_sequence" or "labeled-sequence" => "uma sequência anotada",
        _ => $"a forma {code}",
    };

    /// <summary>What an accommodation loses, by the code of the loss (#81).</summary>
    internal static string LossOf(string code) => code switch
    {
        "author" => "A autoria por mensagem: o material trazia o autor de cada unidade, e a forma recebida não guarda autor.",
        "instant" => "O instante de cada unidade e, com ele, a ordem no tempo: a forma recebida não guarda quando cada unidade foi dita.",
        "replies_to" => "A estrutura de respostas: o material dizia qual unidade respondia a qual, e a forma recebida não guarda a relação.",
        "passages" => "Os trechos rotulados: o material marcava onde cada rótulo valia no texto, e a forma recebida não guarda trecho.",
        "thread" => "O fio da conversa: o material trazia várias unidades em sequência, lidas como uma manifestação isolada.",
        _ => $"Perda registrada: {code}.",
    };

    /// <summary>What the counts by step leave out: the trail, what was removed and the passages still to be pseudonymized (#842).</summary>
    internal const string StepsNote = "Só as contagens por passo. O rastro com as posições de cada edição fica cifrado e não vem a esta tela; "
        + "o que foi removido não aparece em lugar nenhum; os trechos que vão ser pseudonimizados seguem no texto até a fase 5.";

    /// <summary>Why the review shows no text of a withheld item, and the only way out of the batch with it in the sample.</summary>
    internal const string WithheldNote = "O item retido não foi liberado para a versão que guarda: a revisão não mostra o texto dele, "
        + "e o lote com ele na amostra só sai pela recusa no item retido.";

    /// <summary>The name of a step of the sanitization, by its code; one the screen does not know is said by its code.</summary>
    internal static string StepOf(string code) => code switch
    {
        "codificacao" => "Reparo da codificação",
        "artefatos" => "Retirada do artefato de formato",
        "identificadores" => "Remoção do identificador estruturado",
        "datas" => "Troca da data escrita",
        "destinos" => "Aplicação dos destinos",
        _ => $"Passo {code}",
    };

    /// <summary>What the pseudonymization says when the text named no one and only the authors became markers.</summary>
    internal const string OnlyAuthors = "Nenhum nome no texto: só os autores viraram marcador.";

    /// <summary>The kinds of marker in the order of the table.</summary>
    private static readonly string[] MarkerOrder = ["person", "place", "organization", "author"];

    /// <summary>The name of a kind of marker, by its code; one the screen does not know is said by its code.</summary>
    internal static string MarkerKindOf(string kind) => kind switch
    {
        "person" => "Pessoa",
        "place" => "Lugar",
        "organization" => "Organização",
        "author" => "Autor de mensagem",
        _ => $"Tipo {kind}",
    };

    /// <summary>Where a kind of marker goes in the table: people, places, organizations, then authors, and one the screen does not know at the end.</summary>
    internal static int MarkerOrderOf(string kind)
    {
        var known = Array.IndexOf(MarkerOrder, kind);
        return known < 0 ? MarkerOrder.Length : known;
    }

    /// <summary>Whether the submission declared where the material came from; the origin itself is kept sealed and never shown.</summary>
    internal static string OriginOf(bool declared) => declared ? "Declarada e guardada selada" : "Desconhecida, como declarado no envio";

    /// <summary>Why a batch holds no item, by its state.</summary>
    internal static string NoItemsOf(BatchState state) => state switch
    {
        BatchState.Rejected => "O lote foi rejeitado na entrada, e nenhum item do material foi gravado.",
        BatchState.Open => "O lote ainda está em curso; os itens aparecem aqui quando forem gravados.",
        BatchState.Accepted => "O lote foi aceito sem nenhum item gravado.",
        _ => throw new UnreachableException(),
    };
}
