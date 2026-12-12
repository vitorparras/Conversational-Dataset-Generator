# 0077 — A lista das exclusões de analisador é o `.editorconfig`

> Decisão vigente. 2026-12-12. Substitui a [0042](0042-supressao-de-analisador.md) só na lista das
> regras desligadas por arquivo ("Hoje são quatro" e os quatro itens que seguem).

## Contexto

A 0042 manda desligar regra só no `.editorconfig` da raiz, com o motivo escrito logo acima, e
lista quatro exclusões por arquivo: S6585, S1200, CA2100 e S2221. A lista já não conferia: o
`.editorconfig` desligava regra em nove seções por arquivo, entre elas CA2100 em mais três
arquivos e S6585 também em `core/src/Core.Host/Settings/ConfigurationFile.cs`. Com a
[0071](0071-analisadores-no-nivel-recomendado.md),
S6585 e S1200 saíram do conjunto de erro, e as três exclusões delas deixaram de ter efeito
([#1192](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/1192)). Manter a
lista na decisão obriga a substituí-la a cada exclusão que entra ou sai.

## Decisão

**O `.editorconfig` da raiz é a única lista das regras desligadas, cada uma com o motivo na linha
de comentário logo acima.** Sai da 0042 a lista das exclusões por arquivo. O resto da 0042
continua: nenhuma regra se desliga fora do `.editorconfig` da raiz, e cada exclusão vive numa seção
que nomeia o arquivo, salvo S1309, S1451 e S4055 em todo `*.cs`.

Saem as três exclusões sem efeito: S6585 em
`core/src/Core.Platform/Logging/LineConsoleFormatter.cs` e em
`core/src/Core.Host/Settings/ConfigurationFile.cs`, e S1200 em
`core/src/Core.Host/CompositionRoot.cs`. As duas regras estão fora do perfil padrão do Sonar e
fora das regras que a 0071 mantém como erro, e o próprio analisador as deixa desligadas. Nenhuma
outra regra muda de estado.

## Como se impõe

O `RootExclusions` só conta como exclusão a regra com uma linha de motivo logo acima e, salvo as
três de todo `*.cs`, numa seção que nomeia um arquivo. O `AnalyzerConfigRules` e o
`SonarSeverityRules` recusam, por id e em massa, toda regra rebaixada que essa lista não cubra.

## Alternativas recusadas

- **Atualizar a lista da 0042 a cada exclusão:** uma decisão nova por linha de configuração, e a
  lista se desatualizou mesmo assim.
- **Manter as exclusões sem efeito:** o motivo escrito para uma regra que não reprova engana quem
  lê o `.editorconfig`.

## Consequências

Quem quer saber o que está desligado lê o `.editorconfig` da raiz. **Piora:** uma exclusão nova
deixa de passar por decisão; restam o motivo que o teste exige e a revisão do pull request.

## O que reabre esta decisão

Uma exclusão chegar ao `main` desligando uma regra de segurança sem que a revisão a aponte.

Ver [regras de escrita](../regras-de-escrita.md).
