# 0075 — Os canários de arquitetura saem

> Decisão vigente. 2026-12-11. Substitui a [0042](0042-supressao-de-analisador.md) e a
> [0071](0071-analisadores-no-nivel-recomendado.md) só nas frases de "Como se impõe" que citam os
> canários e a fixture por rota.

## Contexto

A 0042 impõe a guarda também por canários: o do log e o do Sonar plantam achados em cada tipo de
cada fonte e exigem o erro no build real, e cada rota tem uma fixture que a guarda recusa. A 0071
acrescenta que o canário do Sonar planta S134. Os canários testam a própria régua: cada um monta
uma cópia com a violação plantada e a recompila, numa perna própria da CI.

A troca das ferramentas da verificação de código
([#1105](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1105)) teve a
prova de aceite nos ensaios
[#1214](https://github.com/vitorparras/Conversational-Dataset-Generator/pull/1214),
[#1219](https://github.com/vitorparras/Conversational-Dataset-Generator/pull/1219),
[#1225](https://github.com/vitorparras/Conversational-Dataset-Generator/pull/1225) e
[#1228](https://github.com/vitorparras/Conversational-Dataset-Generator/pull/1228). Servida essa
prova, a
[#1106](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1106) apaga as
verificações que testam a própria régua.

## Decisão

**A guarda da 0042 e da 0071 se impõe pelas regras que julgam o build de produção, sem canário e
sem fixture por rota.** Saem as frases da 0042 sobre os canários do log e do Sonar e sobre a
fixture de cada rota, e a frase da 0071 sobre o canário do Sonar. O resto das duas continua:
as regras da invocação do compilador, as da saída da build, o `SonarSeverityRules` e o
`AnalyzerConfigRules` seguem no `Core.Tests.Architecture`, sobre os projetos de produção.

## Alternativas recusadas

- **Manter os canários na régua noturna:** continua testando a régua com a régua, que é o que a
  #1106 apaga, e uma falha deles à noite não bloqueia o pull request que a causou.
- **Manter as fixtures sem os canários:** fixture que nenhum teste constrói é peso sem prova.

## Consequências

A CI perde a perna dos canários, e o check "Testes do núcleo (canários)" deixa de existir; o
"Portão do pull request" e os jobs de que ele depende não mudam. **Piora:** uma regra que passe
a aceitar tudo sem reprovar nada em produção não é mais apanhada por um achado plantado; resta a
revisão do pull request que a altera. Sai também a comparação entre o que o compilador recebe no
build que a guarda vê e no build do gate, que montava a sua cópia como os canários.

## O que reabre esta decisão

Uma regra de arquitetura aceitar uma violação que chegou a `core/src`.

Ver [regras de escrita](../regras-de-escrita.md).
