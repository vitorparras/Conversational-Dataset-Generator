# Rota

> Norma vigente. 2026-11-15.

Peça que liga um endereço HTTP a uma operação. Vive em `core/src/Core.Host/Endpoints`, uma classe
`internal static` com `Map` e um método por verbo.

## Exemplar

`core/src/Core.Host/Endpoints/ChainVerificationEndpoint.cs` para rota que só lê, e
`core/src/Core.Host/Endpoints/SealScreensEndpoint.cs` para tela com formulário.

- Toda rota declara quem a alcança com `ScreenAccess` nos metadados, inclusive a que devolve JSON
  (`ChainVerificationEndpoint`, linha 16; `SealScreensEndpoint`, linha 18, ligada nas linhas 26 a
  28). A aberta a todos que entraram diz `ScreenAccess.Everyone`.
- A rota não decide: chama a operação de estado (`ChainState`, `SealState`) e traduz o resultado.
  O `switch` sobre o desfecho cobre todos os valores e o resto é defeito (`SealScreensEndpoint`,
  linhas 57 a 64, o braço do resto na linha 63).
- Indisponível responde 503 pela página que diz isso (`ScreenResult.Unavailable`, linha 60, ou a
  própria tela com código 503, linha 85); POST que deu certo responde 303 com `PageRedirect.Of`
  (linha 59).
- O formulário e a sessão se leem em `RequestReader`
  (`core/src/Core.Host/Endpoints/RequestReader.cs`): `FormAsync` devolve o formulário ou nada,
  sem falha quando o corpo não é formulário (`SealScreensEndpoint`, linha 54), e `SessionOf`
  resolve a sessão do cookie.
- Segredo e dado pessoal vão no corpo, nunca no endereço nem no log (comentário da classe).

## Princípio

Responsabilidade única e negação por padrão: a rota é a borda fina entre HTTP e domínio, e nada é
alcançado por omissão (`core/src/Core.Host/Endpoints/ScreenAccess.cs`, linhas 3 a 7).

## Proibido

- Rota sem `ScreenAccess`. A guarda responde 404 à rota que não declara acesso, página ou JSON, e
  `ScreenAccessDeclarationTests` reprova a rota mapeada sem a declaração.
- `Results.StatusCode(503)` cru numa tela (`DomainScreensEndpoint`, linhas 24 a 26); use a página.
- Erro sem corpo numa rota de JSON. Ela responde o erro como ProblemDetails, por `Results.Problem`
  (tipo application/problem+json; `ChainVerificationEndpoint`, linha 30): o texto para quem opera
  vai em `detail` e o resto em extensão. Só o 404 da guarda, igual ao de rota que não existe, o 500
  de falha não prevista e o 403 do `CrossSiteGate` ficam sem corpo; o erro que o framework deixa sem
  corpo ganha o problema em `ProblemBody`, que age só na rota que declara um problema. Cada resposta
  se declara nos metadados da rota (linhas 23 a 26), e a descrição em
  [rotas-json.openapi.json](../rotas-json.openapi.json) acompanha.
- Duas escritas sem transação na mesma rota (`OperatorRegistration`, linhas 32 e 38).
- Ler o corpo do formulário (`Request.Form`) ou obter a pessoa da sessão com
  `Resolve(SessionCookie.Read(...))` na rota; o leitor é o único caminho, e `RequestReaderTests`
  reprova o resto. Exceção: o ato sobre as sessões da pessoa (`ListOf`, `CloseOthersOf`, a troca de
  senha) precisa também do identificador do cookie; ele guarda o identificador numa variável, e a
  pessoa vem do leitor sempre que o ato não precisa do identificador
  (`AccountScreensEndpoint.EndAsync`).
- Proteção contra envio forjado é o `SameSite=Strict` do cookie (`SessionCookie`, linha 8); rota
  que mude estado por GET quebra essa defesa.
