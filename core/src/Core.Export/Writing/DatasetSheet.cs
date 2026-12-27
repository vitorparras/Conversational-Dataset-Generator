using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>The sheet of the set: what it is for, the legal basis declared, its limits and the uses it is for, in fixed sentences and in counts of the other files. It asserts nothing they do not show.</summary>
public static class DatasetSheet
{
    /// <summary>The legal basis of an installation that declares none.</summary>
    public const string DefaultLegalBasis = "estudos por órgão de pesquisa (LGPD art. 7º, IV, e art. 11, II, c)";

    internal static DatasetFile Of(DatasetContent content, IReadOnlyCollection<DatasetFile> files)
    {
        var campaign = JsonNode.Parse(BytesOf("campanha.json").Span)!;
        return DatasetJson.Lines("ficha.md", [
            $"""
            # Ficha do conjunto

            Esta ficha tem frases fixas e contas feitas sobre os outros arquivos do conjunto.

            ## Motivação

            O conjunto guarda textos anotados com as categorias de **taxonomia.json**, com o que cada pessoa decidiu
            à parte, para que quem o recebe possa recalcular a concordância.

            ## O que ele tem

            - Domínio: `{DatasetJson.Of(content.Domain)}`
            - Taxonomia: `{DatasetJson.Of(content.Selection.Version)}`
            - Itens: {LinesOf("itens.jsonl")}
            - Leituras: {LinesOf("anotacoes.jsonl")}
            - Leituras de itens não decidíveis, que saem sem o texto: {LinesOf("fora.jsonl")}
            - Arbitragens: {LinesOf("arbitragens.jsonl")}
            - Pessoas na campanha: {campaign["pessoas"]!.AsArray().Count}

            ## Base legal

            Declarada por quem exporta, e impressa sem conferência: {content.LegalBasis}

            ## Como o texto foi tratado

            - O texto é pseudonimizado, não anônimo: enquanto existir o mapa que liga cada marcador a um nome, ele
              é dado pessoal.
            - A pseudonimização é a que troca os nomes, e quem recebe não a refaz: ela depende do mapa, que não
              está no conjunto.
            - **sanitizacao.jsonl** mostra as etapas da sanitização, cada uma com ao menos um caso: a entrada, o que o
              serviço de linguagem acha nela e a saída esperada. Os valores são inventados, e o documento, o
              telefone e o e-mail são também inválidos. Na versão que **manifesto.json** declara para esse arquivo, a
              entrada tem de dar aquela saída.
            - Os instantes das mensagens foram deslocados por um mesmo número de dias inteiros, que não é declarado.

            ## Vieses e limites

            - O conjunto é o recorte de uma campanha. Nenhum arquivo mostra que ele represente outros textos ou outras
              pessoas.
            - Itens sorteados: {campaign["itens_sorteados"]}. Itens sorteados que não estão em arquivo nenhum: {campaign["itens_que_faltam"]}.
              **campanha.json** diz por quê.
            - As categorias podem ter números de itens muito diferentes. **manifesto.json** traz o de cada uma.
            - A ferramenta sugeria categorias a quem anotava: {((bool)campaign["regras"]!["com_sugestao"]! ? "sim" : "não")}.
            - Feriado, ano solto e evento nomeado podem ter ficado no texto e dar pista da data verdadeira.
            - Quem conhece o caso pode reconhecer uma pessoa pelo que o texto conta.
            - A marca da entrega não resiste a quem a apague, e a ferramenta não prova onde o selo está guardado.

            ## Usos recomendados

            - Pesquisa e uso acadêmico, sem fim comercial, nos termos do contrato de acesso.
            - Sem repasse a terceiros e sem tentar identificar ninguém, nem cruzando com outra base.
            - Ao citar, diga o domínio, a taxonomia e o resumo do conjunto, que está em **manifesto.json**.
            """
        ]);

        ReadOnlyMemory<byte> BytesOf(string name) => files.Single(file => file.Name == name).Content;

        int LinesOf(string name) => BytesOf(name).Span.Count((byte)'\n');
    }
}
