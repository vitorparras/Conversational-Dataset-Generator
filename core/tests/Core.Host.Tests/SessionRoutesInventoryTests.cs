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
    /// The only routes that answer with no session: the entry (page, form and JSON), the first person (page and form, only while nobody is registered), the status, and the script and
    /// style of the screens the entry page needs.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        "GET /entrada", "POST /entrada", "GET /primeira-pessoa", "POST /primeira-pessoa", "POST /session", "GET /status", "GET /screens/client.css", "GET /screens/client.js",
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
            "DELETE /account/sessions/{id}", "DELETE /session", "GET /", "GET /account/sessions", "GET /audit/server", "GET /avisos", "GET /configuracao",
            "GET /configuracao/alteracoes", "GET /configuration",
            "GET /custodia", "GET /custodia/selo", "GET /custodia/verificar", "GET /custody/seal", "GET /custody/verification", "GET /dominios", "GET /estado-do-sistema", "GET /esvaziamento",
            "GET /esvaziamento/confirmar", "GET /ingestion/batches", "GET /ingestion/batches/{id:long}", "GET /ingestion/gate", "GET /lotes", "GET /lotes/novo",
            "GET /lotes/{id:long}", "GET /lotes/{id:long}/revisao", "GET /lotes/{id:long}/revisao/itens/{place:int}/achado",
            "GET /lotes/{id:long}/revisao/itens/{place:int}/retido", "GET /lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado",
            "GET /minha-conta", "GET /minha-conta/email", "GET /minha-conta/senha",
            "GET /minha-conta/sessoes/encerrar", "GET /minha-conta/sessoes/encerrar-outras", "GET /pessoas", "GET /pessoas/nova", "GET /pessoas/{id}/email",
            "GET /reversao/autorizar", "GET /reversao/autorizar/{id:long}", "GET /reversao/meus-pedidos", "GET /reversao/meus-pedidos/{id:long}",
            "GET /reversao/meus-pedidos/{id:long}/revelar", "GET /reversao/pedir",
            "GET /sanitizacao", "GET /sanitizacao/reexecucoes/{id:long}", "GET /sanitizacao/reexecutar", "GET /session",
            "GET /versions",
        ];
        Assert.Equal(
            [
                .. expected,
                "POST /account/password",
                "POST /analysis",
                "POST /avisos/{id}/lido",
                "POST /configuracao/alteracoes",
                "POST /configuracao/alteracoes/decisao",
                "POST /custodia/selo/confirmar",
                "POST /custodia/selo/emitir",
                "POST /custodia/verificar",
                "POST /custody/seal/confirmation",
                "POST /custody/verification",
                "POST /esvaziamento/confirmar",
                "POST /ingestion/submissions",
                "POST /lotes/novo",
                "POST /lotes/{id:long}/amostra",
                "POST /lotes/{id:long}/revisao/aprovar",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/achado",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/retido",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/revisado",
                "POST /lotes/{id:long}/revisao/itens/{place:int}/sem-pseudonimizado",
                "POST /minha-conta/email",
                "POST /minha-conta/senha",
                "POST /minha-conta/sessoes/encerrar",
                "POST /minha-conta/sessoes/encerrar-outras",
                "POST /people",
                "POST /people/{id}/deactivate",
                "POST /pessoas/nova",
                "POST /pessoas/{id}/email",
                "POST /reversao/autorizar/{id:long}",
                "POST /reversao/meus-pedidos/{id:long}/revelar",
                "POST /reversao/pedir",
                "POST /saida",
                "POST /sanitizacao/reexecutar",
                "PUT /people/{id}/password",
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
