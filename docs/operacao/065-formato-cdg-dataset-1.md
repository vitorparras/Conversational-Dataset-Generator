# 065 — O formato cdg-dataset/1 do conjunto exportado

> Operacional. 2026-12-26.

O conjunto exportado é um ZIP ([0104](../decisoes/0104-formato-do-conjunto-exportado.md)). Quem o
escreve é o `DatasetWriter`, e este documento diz o que cada arquivo tem, para quem o recebe.

## Como conferir

Numa pasta com o ZIP aberto, `sha256sum -c RESUMOS` confere cada arquivo do conteúdo. O resumo do
conjunto é o SHA-256 do próprio **RESUMOS**, e está no manifesto em **resumo**. Ele não cobre o
manifesto nem o ZIP: a compressão pode dar outros bytes noutra máquina, com o mesmo conteúdo.

O mesmo recorte, com o mesmo estado, dá sempre os mesmos arquivos. Entre duas entregas dele só
mudam, no manifesto, os campos que **varia_por_entrega** nomeia: a marca e o topo da cadeia.

## Os arquivos

Tudo em UTF-8, com uma linha por registro nos `.jsonl`, chaves em ordem fixa e linhas ordenadas pelo
código, que é sorteado: a ordem não diz qual item entrou antes.

| Arquivo | O que tem |
|---|---|
| **manifesto.json** | De onde o conjunto saiu, o que ele tem, o que ficou fora e o resumo |
| **itens.jsonl** | Os itens, um por linha: a mensagem, o comentário ou o documento |
| **anotacoes.jsonl** | As leituras de cada pessoa, uma por linha, sem juntar nem decidir |
| **arbitragens.jsonl** | O que uma terceira pessoa decidiu onde duas leituras divergiram |
| **fora.jsonl** | As leituras dos itens não decidíveis, sem o texto ([0103](../decisoes/0103-nao-decidivel-sai-so-pelas-leituras.md)) |
| **campanha.json** | O que se declarou antes de anotar, e o sorteio |
| **taxonomia.json** | A versão inteira da taxonomia, com a definição e os exemplos de cada categoria |

## Os itens

```json
{"codigo":"K7QM2XW9ABCD3FGH","conversa":"K7QM2XW9ABCD3FGH","posicao":1,"responde_a":null,"instante":"2019-05-05T08:00:00Z","autor":"PESSOA_1","forma":"conversation","texto":"TEXTO_1","repete":null}
```

- **conversa:** o código do primeiro item dela que está no conjunto. Item sem conversa traz nulo.
- **forma:** `conversation`, `comment` ou `document`.
- **posicao** e **responde_a:** o lugar na conversa e o lugar da mensagem respondida. Um lugar que
  falta é de item que ficou fora.
- **instante:** deslocado ([0102](../decisoes/0102-so-saem-instantes-das-mensagens.md)). Os
  intervalos e a hora do dia são os verdadeiros; a data e o dia da semana, não.
- **repete:** o menor código entre os itens do conjunto com o mesmo conteúdo, quando não é este.

## As leituras

- **alvo:** o item, ou a conversa inteira. **pessoa** é o código dela na campanha, o mesmo em todas
  as leituras; nome não sai.
- **segunda_passagem:** o item voltou para a mesma pessoa, e a leitura só se compara com a primeira
  dela. **independente** é falso nessa e em toda outra leitura de quem já tinha lido o item; na
  concordância entre pessoas só entram as independentes.
- **categorias:** em ordem alfabética, que não diz importância. Quem diz é **principal**. As
  **dimensoes** são outro eixo e não competem com as categorias.
- **motivo_de_nao_decidir:** o identificador do motivo, que a taxonomia explica.
- **apoio:** os trechos em que a leitura se apoia, em pontos de código Unicode, com o fim fora do
  trecho; **apoio_no_todo** diz que ela se apoia no item inteiro.
- **escopo:** quanto da conversa a pessoa tinha lido.

Apoio e escopo omitem o código de item que não está em arquivo nenhum.

## As arbitragens

**tipo** é sempre arbitragem, para que ninguém a conte como leitura; as leituras que divergiram
continuam nos outros arquivos. **leitura_escolhida** é o código da pessoa, ou nulo quando
**nao_decidivel**. O **motivo** é um destes:

| Valor | Sentido |
|---|---|
| **other_does_not_fit** | A outra leitura não cabe na definição |
| **definition_ambiguous** | A definição é ambígua |
| **other_lacked_context** | Faltou contexto à outra leitura |
| **other** | Outro motivo |
| **neither_fits** | Nenhuma das leituras serve |
| **taxonomy_reason** | O que está em **motivo_de_nao_decidir** |

## A campanha e o sorteio

As **regras** são as declaradas antes da primeira leitura. As sementes, os códigos das pessoas e os
dos itens, com quem já tinha lido cada um, são o que o sorteio usa.

**A lista só traz código de item que está em algum arquivo do conjunto.** O não decidível está em
**fora.jsonl** e continua nela. O item sem conteúdo disponível e o que ficou fora pela condição de
uso não aparecem. Quando falta algum, **refaz_so_com_o_arquivo** é falso, **itens_que_faltam** diz
quantos e **faltam_por_motivo** os agrupa com as palavras do manifesto. Quando não falta nenhum, o
sorteio se refaz só com o arquivo, salvo se **pelo_codigo** for falso: a campanha é anterior ao
código e foi sorteada por um número que não sai
([0100](../decisoes/0100-codigo-sorteado-por-item.md)).

## A taxonomia

É o arquivo que a instalação carregou ([064](064-arquivo-da-taxonomia.md)), com as chaves dele. O
exemplo que apareceu no material não sai: a categoria fica com as listas de exemplos vazias, e
**exemplos_retirados** diz quantos ela tinha.

## O manifesto

Declara o domínio, a versão da taxonomia, a campanha (pela semente), as versões do núcleo, da
sanitização e do modelo, os itens por forma e por categoria, o período coberto, os limites de
suficiência com o valor medido, a condição de uso e o que ficou **fora**, contado por motivo. A soma
das categorias passa do total quando um item tem mais de uma, e o manifesto avisa.

**Um conjunto contém o outro** quando três coisas valem:

1. os dois têm a mesma **campanha**;
2. o maior não deixou nada de fora pela condição de uso, ou a **condicao_do_contrato** dele é a do
   outro ou vem antes dela em **condicoes_da_mais_restrita**;
3. o maior não tem mais itens "sem conteúdo disponível" do que o outro.

Se a terceira falha, os códigos de **itens.jsonl** decidem.

## O que nunca sai

A procedência e o lote, a condição de cada item, o número interno, o nome de quem anotou, qualquer
instante do sistema, o texto bruto, o mapa de reversão, o glossário e as notas de critério, e o
tamanho do deslocamento.

## Versão

Campo novo que se pode ignorar sobe a menor: **cdg-dataset/1.1**. Mudar nome, sentido ou ordem sobe
a maior, e o leitor antigo deve recusar o arquivo
([0015](../decisoes/0015-versionamento-e-compatibilidade.md)).
