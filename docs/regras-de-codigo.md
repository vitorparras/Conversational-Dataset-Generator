# Regras de código

> Operacional. Vale para todo código fora de `docs/`; autorizada pela [decisão 0040](decisoes/0040-principios-de-codigo.md) e pela [0066](decisoes/0066-limites-viram-relatorio.md).

**Imposta** reprova; **relatada** sai no log ou resumo do job, sem reprovar; **revisão**, escrita.

## 1. Princípios (lista de revisão)

SOLID inteiro: responsabilidade única e inversão de dependência em toda classe; aberto/fechado,
substituição e segregação só nos pontos de extensão que a arquitetura declara substituíveis. Nome
diz o quê; função faz uma coisa, num só nível de abstração. DRY a partir da terceira repetição,
não antes. YAGNI: nada para necessidade sem requisito ou issue. Composição sobre herança: herança
só para contrato sem estado. DDD entra na Fase 2, quando houver domínio a modelar.

## 2. Limites (relatados: tamanho; impostos: `Core.Tests.Architecture`, testes Python, `ruff`)

Relatados: arquivo até 250 linhas; método até 40; até 4 parâmetros, senão objeto de parâmetros
(interface alheia implementada explicitamente dita a assinatura); aninhamento até 2 níveis.
Impostos: uma classe pública por arquivo, salvo no serviço, que tem um módulo por assunto
([0072](decisoes/0072-um-modulo-por-assunto-no-servico.md)); tipo nomeado, não tupla, em
assinatura pública. Testes Python: `language-service/tests/architecture/` e
`tools/tests/architecture/`. Em revisão: a tupla em Python e a classe pública única em `tools/`.

## 3. Composição (imposta: `CompositionRootTests`, teste do serviço; interface, revisão)

Uma raiz de composição por executável, com a injeção de dependência nativa da plataforma; o ponto
de entrada só a chama, em até 20 linhas. Nenhum `new` de serviço fora da raiz. Interface só onde a
arquitetura declara substituição (revisão); o resto é classe concreta injetada.

## 4. Sem gancho de teste (imposto: `NoTestHookTests`, teste do serviço)

Nenhum membro público existe para teste. O teste observa comportamento. Internos visíveis só ao
projeto de teste do próprio módulo.

## 5. Estado e erros (revisão; impostos no `.editorconfig`: logger, S1312; captura, S2221)

Imutável por padrão. Máquina de estados por enumeração, nunca por texto. Concorrência confinada a
um tipo pequeno, testado isolado. Falha esperada volta como tipo de resultado; exceção é defeito.
Captura genérica só no último nível do executável. Mensagem a quem opera em português; mensagem de
exceção interna em inglês ([decisão 0039](decisoes/0039-idioma-do-codigo-e-do-texto.md)); uma
classe não mistura as duas. Logger injetado: construtor primário, nunca campo; S1312 sem exclusão.

## 6. Formatação (imposta; o resto, em revisão)

`dotnet format` e `ruff` reprovam na CI; `.editorconfig` e o projeto Python são a única fonte de
estilo. O `pyright` estrito impõe parâmetro anotado; revisão: retorno e variável anotados, dados
imutáveis, esquema só na borda HTTP. Supressão: [decisão 0042](decisoes/0042-supressao-de-analisador.md),
com a lista no `.editorconfig` ([0077](decisoes/0077-exclusoes-de-analisador-no-editorconfig.md)).
O código de teste do núcleo compila sem analisadores, salvo ao fim da fase
([0076](decisoes/0076-analisadores-nos-testes-ao-fim-da-fase.md)).

## 7. Testes (lista de revisão)

Arrange-Act-Assert; um comportamento por teste, nomeado por ele; sem condicional no teste.
Teste de tela localiza por papel, ou por id onde não há papel, e não fixa frase nem HTML literal:
o texto entra pela constante da tela ou pelo dado que o teste passou, salvo quando o próprio texto
é a garantia. O teste antigo migra quando o arquivo for tocado.

## 8. Comentário (lista de revisão)

Nenhum membro é obrigado a ter documentação. Documentação de API só na fronteira pública entre
módulos; nos outros métodos, no máximo um sumário de uma frase. Comentário no corpo é raro e diz o
porquê. Todo comentário descreve o código como é hoje, sem contar como chegou lá, é mais curto que
o código que explica, não cita regra e não traz número de issue, de pull request nem de decisão;
nome de teste também não.

## 9. Pull request (imposto: `tools/ci/migration_order.sh`; tamanho, task e descrição, em revisão)

O tamanho não é medido ([0070](decisoes/0070-tamanho-do-pr-deixa-de-ser-medido.md)); cada pull
request cabe numa revisão. Imposto: migração só se cria, `AAAAMMDDHHMM-nome`.

## 10. Código seguro (impostos: `static_analysis`, `secrets` e os testes citados; o resto, revisão)

As quatro famílias da análise estática
([012](operacao/012-dependencias-e-analise-estatica.md)) reprovam no `static_analysis`, inclusive
no código de teste, fora os exemplos das próprias regras (`tools/ci/tests/semgrep`), e o token no
diff, no `secrets`. Aleatório que protege algo vem do gerador criptográfico da plataforma
(revisão).

Rota nova nasce negada: declara o acesso da tela e fica atrás do portão
(`EveryMappedRouteDeclaresScreenAccess`; `EveryOtherRouteTheHostMapsIsBehindTheGate`). O domínio
vem da concessão da sessão, nunca de parâmetro, e o banco recusa a linha de outro
(`WritingARowOfAnotherDomainIsRefusedByTheDatabase`). O banco é aberto com o menor privilégio,
conferido na partida (`StartWithTheOwnerRoleIsRefusedByThePrivilegeCheck`); a migração concede
ao papel `app`, nunca a `PUBLIC` (revisão). O serviço de
linguagem recusa quem não traz o segredo (`test_request_without_secret_is_refused_with_401`), e o
núcleo exige dele a prova (`EveryConnectionAsksForTheProofOfANonceOfItsOwn`).

Texto do material não vai a log, a mensagem de erro nem a tela fora da leitura registrada; o log o
redige mesmo sem marca (`UnmarkedTextPassedToTheLogIsRedactedAnyway`), e o erro sai sem detalhe
(`APageThatFailsIsA500OnTheBasePageWithNothingOfTheFailure`). Falha fecha: o lote que não se
pseudonimiza é rejeitado, e com a cadeia quebrada nada novo se autoriza
(`BatchRejectedForAnalysisLeavesNoPseudonymizedText`; `BrokenChainRefusesNewAuthorizations`).
Entrada de fora tem limite na borda
(`AContentPastTheLimitIsRefusedAtTheFirstByteExceedingAndNothingMoreIsRead`).

Código que abre uma ameaça nova traz o teste da defesa e a linha no
[modelo de ameaça](arquitetura/023-modelo-de-ameaca.md) (revisão).
