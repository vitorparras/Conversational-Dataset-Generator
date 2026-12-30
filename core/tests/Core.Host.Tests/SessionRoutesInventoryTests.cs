using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests;

/// <summary>
/// Every route the host maps asks for a session except the explicit exceptions (issue #495, CA-3): the inventory is read from the routes the composition
/// maps, so a route added later that answers with no session, and is not on the list, fails here. What the inventory cannot see, a branch of the pipeline
/// or a terminal middleware and who may mark a route open, is judged by the architecture rule.
/// </summary>
public sealed class SessionRoutesInventoryTests
{
    /// <summary>
    /// The only routes that answer with no session: the entry (page, form and JSON), the first person (page and form, only while nobody is registered), the definition of the password
    /// by the link of a reset (page and form, only with a link that counts), the status, and the script and style of the screens the entry page needs.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        "GET /entrada", "POST /entrada", "GET /primeira-pessoa", "POST /primeira-pessoa", "GET /senha/definir", "POST /senha/definir", "POST /session", "GET /status", "GET /screens/client.css", "GET /screens/client.js",
    ];

    [Fact]
    public void OnlyTheEntryTheStatusAndTheStyleOfTheScreensAnswerWithNoSession()
    {
        var open = MappedRoutes.Read().Where(route => route.Open).Select(route => route.ToString());

        Assert.Equal(Exceptions.Order(StringComparer.Ordinal), open.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryOtherRouteTheHostMapsIsBehindTheGate()
    {
        var gated = MappedRoutes.Read().Where(route => !route.Open).Select(route => route.ToString()).Order(StringComparer.Ordinal).ToList();
        string[] expected =
        [
            "DELETE /session", "GET /", "GET /acervo", "GET /acervo/itens/{id:long}", "GET /andamento", "GET /annotations/form/conversation/{conversation}", "GET /annotations/form/{item}", "GET /anotar/itens/{id:long}", "GET /anotar/itens/{id:long}/criterios", "GET /anotar/itens/{id:long}/glossario", "GET /arbitragem", "GET /arbitragem/{id:long}", "GET /audit/server", "GET /auditoria/eventos", "GET /auditoria/servidor", "GET /avisos", "GET /campanha", "GET /campanha/atribuicao", "GET /campanha/atribuicao/redistribuir", "GET /campanha/conferir", "GET /campanha/encerrar", "GET /campanha/nova", "GET /campanha/pessoas/{codigo}", "GET /concessoes", "GET /concessoes/nova",
            "GET /concessoes/{id:long}/renovar", "GET /concessoes/{id:long}/revogar", "GET /concordancia", "GET /concordancia/{id:long}", "GET /configuracao",
            "GET /configuracao/alteracoes", "GET /criterios",
            "GET /custodia", "GET /custodia/adulteracao", "GET /custodia/selo", "GET /custodia/verificar", "GET /custody/verification", "GET /dominios", "GET /estado-do-sistema", "GET /esvaziamento",
            "GET /esvaziamento/confirmar", "GET /exportacoes", "GET /exportacoes/adulteracao", "GET /exportacoes/nova", "GET /exportacoes/{id:long}", "GET /exportacoes/{id:long}/aprovacao",
            "GET /exportacoes/{id:long}/aprovar", "GET /exportacoes/{id:long}/entrega", "GET /exportacoes/{id:long}/historico", "GET /exportacoes/{id:long}/liberar/{finding:long}", "GET /exportacoes/{id:long}/recusar", "GET /glossario", "GET /lista", "GET /lotes", "GET /lotes/novo",
            "GET /lotes/{id:long}", "GET /lotes/{id:long}/revisao", "GET /lotes/{id:long}/revisao/itens/{place:int}/achado",
            "GET /lotes/{id:long}/revisao/itens/{place:int}/retido", "GET /lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado",
            "GET /minha-conta", "GET /minha-conta/email", "GET /minha-conta/senha",
            "GET /minha-conta/sessoes/encerrar", "GET /minha-conta/sessoes/encerrar-outras", "GET /parecer", "GET /pessoas", "GET /pessoas/nova", "GET /pessoas/{id}/email", "GET /pessoas/{id}/reposicao",
            "GET /relatos", "GET /relatos/{id:long}", "GET /relatos/{id:long}/confirmar", "GET /relatos/{id:long}/rejeitar",
            "GET /reversao/autorizar", "GET /reversao/autorizar/{id:long}", "GET /reversao/meus-pedidos", "GET /reversao/meus-pedidos/{id:long}",
            "GET /reversao/meus-pedidos/{id:long}/revelar", "GET /reversao/pedir",
            "GET /sanitizacao", "GET /sanitizacao/reexecucoes/{id:long}", "GET /sanitizacao/reexecutar", "GET /session", "GET /taxonomia", "GET /taxonomy",
        ];
        Assert.Equal(
            [
                .. expected,
                "POST /acervo/itens/{id:long}",
                "POST /analysis",
                "POST /annotations",
                "POST /anotar/itens/{id:long}",
                "POST /anotar/itens/{id:long}/glossario",
                "POST /arbitragem/{id:long}",
                "POST /avisos/{id}/lido",
                "POST /campanha",
                "POST /campanha/atribuicao/redistribuir",
                "POST /campanha/conferir",
                "POST /campanha/encerrar",
                "POST /campanha/pessoas/{codigo}",
                "POST /concessoes/nova",
                "POST /concessoes/{id:long}/renovar",
                "POST /concessoes/{id:long}/revogar",
                "POST /concordancia/medir",
                "POST /configuracao/alteracoes",
                "POST /configuracao/alteracoes/decisao",
                "POST /criterios",
                "POST /custodia/adulteracao",
                "POST /custodia/selo/confirmar",
                "POST /custodia/selo/emitir",
                "POST /custodia/verificar",
                "POST /custody/verification",
                "POST /esvaziamento/confirmar",
                "POST /exportacoes/adulteracao",
                "POST /exportacoes/nova",
                "POST /exportacoes/{id:long}/aprovar",
                "POST /exportacoes/{id:long}/liberar/{finding:long}",
                "POST /exportacoes/{id:long}/produzir",
                "POST /exportacoes/{id:long}/recusar",
                "POST /exportacoes/{id:long}/retirar",
                "POST /glossario",
                "POST /lotes/novo",
                "POST /lotes/{id:long}/amostra",
                "POST /lotes/{id:long}/interrompido",
                "POST /lotes/{id:long}/revisao/aprovar",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/achado",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/retido",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/revisado",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado",
                "POST /minha-conta/email",
                "POST /minha-conta/senha",
                "POST /minha-conta/sessoes/encerrar",
                "POST /minha-conta/sessoes/encerrar-outras",
                "POST /parecer/emitir",
                "POST /people/{id}/deactivate",
                "POST /pessoas/nova",
                "POST /pessoas/{id}/email",
                "POST /pessoas/{id}/reposicao",
                "POST /relatos/{id:long}",
                "POST /relatos/{id:long}/confirmar",
                "POST /relatos/{id:long}/rejeitar",
                "POST /reversao/autorizar/{id:long}",
                "POST /reversao/meus-pedidos/{id:long}/revelar",
                "POST /reversao/pedir",
                "POST /saida",
                "POST /sanitizacao/reexecutar",
                "POST /taxonomia",
                "PUT /anotar/itens/{id:long}/rascunho",
            ],
            gated);
    }

    [Fact]
    public void NoRouteIsShortCircuitedPastTheGate()
    {
        var skipping = MappedRoutes.Read().Where(route => route.ShortCircuited).Select(route => route.ToString());

        Assert.Empty(skipping);
    }

    [Fact]
    public void ShortCircuitedRouteIsSeenByTheInventory()
    {
        var seen = MappedRoutes.Read(app => _ = app.MapGet("/zqx-skipping-7731", () => Results.NoContent()).ShortCircuit());

        var skipping = Assert.Single(seen, route => route.ShortCircuited);
        Assert.Equal("GET /zqx-skipping-7731", skipping.ToString());
    }
}
