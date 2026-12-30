namespace Core.Host.Tests.Privacy;

/// <summary>
/// The reads the host offers, each named by the pattern it is mapped under (issue #106): the ones the sweep calls as a person with no authorization of reversal, and the ones it leaves
/// out, each with what makes it hold nothing of the material. A read mapped and not written here, or written here and no longer mapped, fails the check of the inventory.
/// </summary>
internal static class ReadInventory
{
    /// <summary>Every read of the host: the pattern, and why it is left out of the sweep; none when the sweep calls it.</summary>
    internal static readonly IReadOnlyDictionary<string, string?> Reads = new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["/acervo"] = null,
        ["/acervo/itens/{id:long}"] = null,
        ["/anotar/itens/{id:long}"] = null,
        ["/anotar/itens/{id:long}/criterios"] = null,
        ["/anotar/itens/{id:long}/glossario"] = null,
        ["/arbitragem/{id:long}"] = null,
        ["/lotes"] = null,
        ["/lotes/novo"] = null,
        ["/lotes/{id:long}"] = null,
        ["/lotes/{id:long}/revisao"] = null,
        ["/lotes/{id:long}/revisao/itens/{place:int}/achado"] = null,
        ["/lotes/{id:long}/revisao/itens/{place:int}/retido"] = null,
        ["/lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado"] = null,
        ["/sanitizacao"] = null,
        ["/sanitizacao/reexecutar"] = null,
        ["/sanitizacao/reexecucoes/{id:long}"] = null,
        ["/relatos"] = null,
        ["/relatos/{id:long}"] = null,
        ["/relatos/{id:long}/confirmar"] = null,
        ["/relatos/{id:long}/rejeitar"] = null,
        ["/reversao/pedir"] = null,
        ["/reversao/autorizar"] = null,
        ["/reversao/autorizar/{id:long}"] = null,
        ["/reversao/meus-pedidos"] = null,
        ["/reversao/meus-pedidos/{id:long}"] = null,
        ["/reversao/meus-pedidos/{id:long}/revelar"] = null,
        ["/exportacoes/{id:long}/liberar/{finding:long}"] = null,
        ["/esvaziamento"] = null,
        ["/esvaziamento/confirmar"] = null,
        ["/andamento"] = "The counts of the domain by condition and by state, which only the evaluation reaches; the sweep reads it as the evaluation.",
        ["/"] = "The home page: the menu of the screens the function reaches.",
        ["/entrada"] = "The sign-in form, read before any session.",
        ["/primeira-pessoa"] = "The form that makes the first person, while nobody is registered.",
        ["/senha/definir"] = "The form that defines a password by a link, read before any session.",
        ["/session"] = "Answers whether the session stands, with no body.",
        ["/minha-conta"] = "The account of the person who asks.",
        ["/minha-conta/email"] = "The address of the person who asks.",
        ["/minha-conta/senha"] = "The form that changes the password.",
        ["/minha-conta/sessoes/encerrar"] = "The confirmation that ends the session.",
        ["/minha-conta/sessoes/encerrar-outras"] = "The confirmation that ends the other sessions.",
        ["/pessoas"] = "The people of the installation, by name and function.",
        ["/pessoas/nova"] = "The form that registers a person.",
        ["/pessoas/{id}/email"] = "The address of a person.",
        ["/pessoas/{id}/reposicao"] = "The confirmation that resets the password of a person, by name.",
        ["/avisos"] = "The notices of the installation to the person.",
        ["/concordancia"] = "The last measurement of the campaign, which only the evaluation reaches: numbers, the codes of the categories and of the people, never a name nor a word of the material.",
        ["/concordancia/{id:long}"] = "The same, of the campaign asked for.",
        ["/parecer"] = "The last opinion on the set of the campaign: its answers and counts, with the numbers of the items only to the curation, never a name nor a word of the material.",
        ["/exportacoes"] = "The requests to export of the domain: number, count of items, day, what was decided, the first of the digest of what was produced and the day it was taken, never who receives them nor a word of the material.",
        ["/exportacoes/{id:long}"] = "The last production of an export: its checks, the digest of the content and what stopped it, by counts and by the number of the item, never who receives it nor a word of the material.",
        ["/exportacoes/{id:long}/aprovacao"] = "A request to export, with its totals then and now; who receives it is opened to who decides on it, and the opening is recorded first.",
        ["/exportacoes/{id:long}/aprovar"] = "The confirmation of the approval, with who receives it opened again, and the opening is recorded first.",
        ["/exportacoes/{id:long}/entrega"] = "The delivery of an export: its mark and digests, or its confirmation, where who receives it is opened to whoever asked, and the opening is recorded first.",
        ["/exportacoes/{id:long}/historico"] = "An export from the asking to the delivery: who did each act, by name, its totals, the digests and the mark; who receives it is opened to the curation, and the opening is recorded first.",
        ["/exportacoes/{id:long}/recusar"] = "The reasons to refuse a request, without who receives it.",
        ["/exportacoes/adulteracao"] = "The tampering the domain has not decided on: the protocol of the document that concluded it and the day, never who recorded it nor a word of the material.",
        ["/exportacoes/nova"] = "What would leave of the campaign that closed last and what stops it: counts, conditions and the codes of the categories, never an item nor a word of the material; asked again, who receives it is opened to whoever asked, and the opening is recorded first.",
        ["/campanha"] = "The campaign of the domain: what was declared and when, who annotates, by name, and the counts of its items, never a word of the material.",
        ["/campanha/nova"] = "The form that declares a campaign, with who annotates in the domain, by name.",
        ["/campanha/conferir"] = "Nothing: it leads to the form that declares a campaign.",
        ["/campanha/encerrar"] = "The confirmation that closes the campaign, with how many of its items are lacking.",
        ["/campanha/atribuicao"] = "Who has what of the campaign, by code: counts and the seeds of the draws, never a name nor a word of the material.",
        ["/campanha/atribuicao/redistribuir"] = "The confirmation of the new draw, with how many items each code would receive.",
        ["/campanha/pessoas/{codigo}"] = "The confirmation that looks up who a code is, with the code alone.",
        ["/arbitragem"] = "The divergences open in the domain, by number of the item, by where the readings differ and by how long: never a word of the material, nor of whom a reading is.",
        ["/criterios"] = "The form that records a decision of criterion, with the questions of the ones in force, typed by the curation and never a word of the material.",
        ["/glossario"] = "The form that records an entry of the glossary, with the terms of the ones in force, typed by the curation, and the doubts of who annotates: each a single word of the pseudonymized text, kept sealed apart from it, with the number of its item and never the text.",
        ["/dominios"] = "The domains, by name.",
        ["/taxonomia"] = "The taxonomy of the domain of work and since when its version is in force: labels and definitions from its file, with the decisions of criterion and the entries of the glossary the curation typed, whose example is looked for in the material before it is kept.",
        ["/lista"] = "The items assigned to the person who asks, by identifier, form and instant, and whether they kept a draft: never a word of the material nor of the draft.",
        ["/annotations/form/{item}"] = "The load of the form and the suggestion, made from the taxonomy alone: random characters and identifiers, never a word of the material.",
        ["/annotations/form/conversation/{conversation}"] = "The same of a conversation: the load and the suggestion, never a word of the material.",
        ["/taxonomy"] = "The taxonomy of the domain of the session, as its file declares it: identifiers, labels and definitions, never a word of the material.",
        ["/concessoes"] = "The grants of the domain, by person, function and last day; the purpose and the term only on the renewal.",
        ["/concessoes/nova"] = "The form that grants access to the domain.",
        ["/concessoes/{id:long}/renovar"] = "The form that renews a grant, with its purpose and the reference of its term.",
        ["/concessoes/{id:long}/revogar"] = "The confirmation that revokes a grant.",
        ["/custodia"] = "The links of the custody chain, by kind, step and digest.",
        ["/custodia/verificar"] = "The form that checks the chain.",
        ["/custody/verification"] = "The result of the check of the chain.",
        ["/custodia/adulteracao"] = "The form that records a break of the chain as tampering, with nothing read.",
        ["/custodia/selo"] = "The seal of the chain, by digest.",
        ["/audit/server"] = "The server log, which the audit guarantee keeps without the parameters of a statement.",
        ["/auditoria/eventos"] = "The events of access of the chain, by person, domain, step and term, without content nor identity revealed.",
        ["/auditoria/servidor"] = "The server log on a screen, without the text of a statement.",
        ["/configuracao"] = "The configuration in force, with no secret.",
        ["/configuracao/alteracoes"] = "The changes of configuration asked for.",
        ["/status"] = "The state of the parts.",
        ["/estado-do-sistema"] = "The state of the parts.",
        ["/screens/client.js"] = "A file of the screens, the same for everyone.",
        ["/screens/client.css"] = "A file of the screens, the same for everyone.",
    };

    /// <summary>The patterns the sweep calls.</summary>
    internal static IEnumerable<string> Swept => Reads.Where(read => read.Value is null).Select(read => read.Key);

    /// <summary>What the inventory and the routes mapped disagree on: each read mapped and not written here, and each one written here that is no longer mapped.</summary>
    /// <param name="mapped">The routes the host maps.</param>
    internal static IReadOnlyList<string> Disagreements(IEnumerable<MappedRoute> mapped)
    {
        var reads = mapped.Where(route => route.Method == "GET").Select(route => route.Pattern).ToHashSet(StringComparer.Ordinal);
        return [.. reads.Where(read => !Reads.ContainsKey(read)).Select(read => $"GET {read} is not in the inventory"),
            .. Reads.Keys.Where(read => !reads.Contains(read)).Select(read => $"GET {read} is no longer mapped")];
    }
}
