# 0071 — Analisadores no nível recomendado da plataforma

> Decisão vigente. 2026-12-10. Substitui a [0042](0042-supressao-de-analisador.md) quanto a todo o
> SonarAnalyzer como erro. Substituída pela [0075](0075-canarios-de-arquitetura-saem.md) no
> canário do Sonar e pela [0076](0076-analisadores-nos-testes-ao-fim-da-fase.md) no código de teste.

## Contexto

O núcleo compilava no nível `latest-all` da plataforma, com a categoria Style como erro e com 142
regras do SonarAnalyzer que o perfil padrão deixa desligadas, ligadas uma a uma no `.editorconfig`.
A maior parte delas julga forma, não defeito, e cada uma reprova o build. A
[0042](0042-supressao-de-analisador.md) partia de todo o Sonar como erro.

## Decisão

**O núcleo compila no nível recomendado da plataforma, com toda regra de segurança, e o Sonar no
perfil padrão; acima disso, só o que guarda dado, segurança e os limites de tamanho.**

- O nível de análise é o recomendado, e o da categoria de segurança é o completo
  (`core/Directory.Build.props`).
- As regras CA2xxx de confiabilidade e uso que o nível recomendado deixa desligadas ficam como erro,
  por id, no `.editorconfig`.
- Do Sonar, além do perfil padrão, ficam como erro S106 (saída padrão no lugar do log), S1312
  (logger), S2221 (captura genérica), S4212 (serialização), S5042 (descompactação) e os limites
  que a [0066](0066-limites-viram-relatorio.md) mantém: S104, S107, S134 e S138.
- A categoria Style volta à severidade de cada regra.

O resto da 0042 continua: nenhum analisador se suprime no código, e desligar uma regra que é erro
exige o motivo no `.editorconfig`.

## Como se impõe

O `SonarSeverityRules` exige como erro as regras do perfil padrão e as mantidas acima; o
`AnalyzerConfigRules` recusa nível do SDK abaixo do recomendado. O canário do Sonar planta S134.

## Alternativas recusadas

- **Manter o nível `latest-all` e as 142 regras:** o build segue reprovando por forma.
- **Nível recomendado sem a categoria de segurança:** derrubaria CA2100, CA3xxx, CA5xxx e as regras
  de desserialização, que guardam SQL, caminho e criptografia.
- **Tirar o Sonar inteiro:** perderia o log, a captura e os limites acima.

## Consequências

O build reprova por defeito e por segurança, não por forma. **Piora:** forma, projeto de API,
nomeação e desempenho que as regras que saíram apontavam passam a depender da revisão.

## O que reabre esta decisão

Um defeito que chegue ao `main` e que uma das regras que saíram teria barrado.

Ver [regras de escrita](../regras-de-escrita.md).
