# 0076 — Analisadores no código de teste só ao fim da fase

> Decisão vigente. 2026-12-12. Substitui a [0071](0071-analisadores-no-nivel-recomendado.md) só
> no código de teste do núcleo (`core/tests`).

## Contexto

A 0071 fixa o nível dos analisadores da compilação para o núcleo inteiro, e o código de teste
compila com eles a cada build: as regras da plataforma, as do Sonar, as de estilo e a de símbolo
banido. O que elas guardam (dado no log, segurança, limites de tamanho) é risco do código que vai
para produção; no teste, cada achado custa uma volta de build sem proteger a entrega
([#1260](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1260)).

## Decisão

**No dia a dia, o código de teste do núcleo compila sem analisadores; ao fim de cada fase, eles
rodam uma vez sobre os testes, e cada achado é triado.**

- `core/tests/Directory.Build.props` desliga os analisadores no build de todo projeto de
  `core/tests`, e o `dotnet format` da CI e da verificação local roda a parte dos analisadores
  fora de `core/tests`; espaço e estilo seguem conferidos nos testes. Os avisos do compilador
  seguem como erro.
- A fixture que prova o símbolo banido (`core/tests/fixtures/logging-banned`) liga os analisadores
  de volta, porque é o achado dela que o teste exige.
- A [revisão de segurança da fase](../operacao/063-revisao-de-seguranca-da-fase.md) compila os
  testes com `-p:RunAnalyzers=true`; cada achado é corrigido ou vira issue antes de a fase fechar.

O resto da 0071 continua: o código de `core/src` compila no nível que ela fixa, e as regras de
arquitetura julgam só os projetos de produção. A análise estática do repositório (`semgrep`,
`ruff` e `pyright`) não muda e segue reprovando também no código de teste.

## Alternativas recusadas

- **Manter os analisadores nos testes a cada build:** o custo continua sem proteger a entrega.
- **Desligar sem rodada de fim de fase:** o achado de teste nunca seria visto.
- **Rebaixar as regras uma a uma para os testes no `.editorconfig`:** uma exclusão por regra, cada
  uma com motivo, para chegar ao mesmo lugar.

## Consequências

O build do dia a dia fica mais curto, e o código de teste deixa de reprovar por forma e por regra
de produção. **Piora:** um defeito que um analisador apontaria no teste, inclusive um símbolo
banido de log, só aparece ao fim da fase; até lá, resta a revisão do pull request.

## O que reabre esta decisão

Uma rodada de fim de fase trazer achado que já tenha causado defeito, ou que a revisão de pull
request devia ter barrado e não barrou.

Ver [regras de escrita](../regras-de-escrita.md).
