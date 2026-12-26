# 0099 — O banco guarda o arquivo inteiro de cada versão da taxonomia

> Decisão vigente. 2026-12-26.

## Contexto

A taxonomia vem de um arquivo ([0004](0004-taxonomia-configuravel.md)), e cada anotação fica com a
versão em que foi feita. Até aqui, o banco guardava da versão só os identificadores e resumos. Se o
arquivo é trocado e o anterior se perde, ninguém mais diz o que cada categoria significava, e o
conjunto exportado precisa levar essas definições. Definição perdida não volta.

## Decisão

**Cada versão gravada leva o arquivo inteiro, como a partida o leu.** O arquivo continua a ser a
fonte: a partida lê dele, e o banco só guarda a cópia do que valeu.

**A versão gravada antes disso recebe o texto uma vez**, na primeira partida com o arquivo dela, e
só se o resumo confere. Depois, o texto não muda nem sai.

**O banco confere o texto contra o resumo da versão**, em toda gravação e na restauração de uma
cópia. Texto de outro arquivo é recusado, mesmo por quem é dono das tabelas.

**O texto fica em claro.** Quem o escreve é quem mantém a instalação, e ele não vem do material: não
é nenhuma das versões que a [0030](0030-qual-texto-fica-em-claro.md) manda cifrar.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Recusar a exportação se o arquivo carregado não for o da campanha | Depende de alguém ter guardado o arquivo antigo; se ele se perdeu, o conjunto não sai mais |
| Guardar só rótulos e definições, em colunas | O resumo é do arquivo inteiro, e não provaria uma parte dele |
| Cifrar o texto | Ele já está em claro na pasta da instalação e nas telas, e a cópia dependeria da chave para dizer o que os rótulos significam |

## Consequências

As definições de uma versão antiga se leem do banco, e a cópia de dados as leva.

O que piora:

- O exemplo que saiu das telas, porque apareceu no material, continua no texto guardado, e em claro.
  Quem usar esse texto fora do banco precisa tirar o exemplo antes.
- Erro ou dado pessoal escrito no arquivo fica no banco e nas cópias: não há caminho para apagá-lo.
- A versão antiga cujo arquivo não volta à partida fica sem o texto. É sempre o caso da que tem o
  formato anterior aos rótulos, que a partida já não lê
  ([064](../operacao/064-arquivo-da-taxonomia.md)).
- Com a cadeia de custódia quebrada, a partida que completaria uma versão é recusada até a cadeia
  ser verificada. Isso alcança a primeira partida depois da atualização.

## O que reabre esta decisão

- A taxonomia passar a trazer texto tirado do material.
- Um pedido de remoção alcançar o que está escrito num arquivo já gravado.
