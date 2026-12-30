# 0120 — O ZIP do conjunto leva também a ficha, em Markdown

> Decisão vigente. 2026-12-30. Substitui a 0104 só quanto aos tipos de arquivo que o ZIP leva.

## Contexto

A [0104](0104-formato-do-conjunto-exportado.md) diz que o conjunto sai num ZIP com arquivos JSON e
JSON por linha. O conjunto leva também uma ficha, que diz para que ele serve, a base legal
declarada, os limites e os usos recomendados. Ela é texto para uma pessoa ler, e não dado para um
programa.

## Decisão

**O conjunto sai num ZIP com arquivos JSON, JSON por linha e uma ficha em Markdown, no esquema
cdg-dataset/1.**

- O que a ficha diz está na [065](../operacao/065-formato-cdg-dataset-1.md). Toda contagem
  dela vem dos outros arquivos (`SheetSaysOnlyWhatTheFileProves`).
- A ficha entra na lista de resumos e no resumo do conjunto, como os outros arquivos
  (`EveryFileButTheManifestIsCheckedByTheListOfDigests`).
- A auditoria de resíduo a lê como lê os outros (`LegalBasisIsReadInTheSheet`).
- O resto da 0104 continua valendo.

## Alternativas recusadas

- **A ficha em JSON.** Quem recebe teria de achar os limites do conjunto dentro de um campo.
- **A ficha fora do ZIP.** O arquivo circularia sem os limites e sem a base legal, e o resumo não a
  cobriria.
- **A ficha em PDF.** Pede biblioteca para escrever e para conferir, e os bytes mudam com a versão
  dela.

## Consequências

- Quem abre o ZIP lê a ficha em qualquer editor de texto.
- **Piora:** quem lê o conjunto por programa encontra um arquivo que não é JSON e precisa pulá-lo.
- **Piora:** mudar uma frase da ficha muda o resumo do conjunto, mesmo com os dados iguais.

## O que reabre esta decisão

- Um repositório de publicação que exija a ficha noutro formato.
- Um programa que precise ler da ficha algo que os outros arquivos não trazem.
