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

Tudo em UTF-8, com uma linha por registro nos `.jsonl` e chaves em ordem fixa. As linhas se ordenam
por códigos, que são sorteados: a ordem não diz qual item ou conversa entrou antes. O item
sem conversa entra na ordem pelo próprio código.

| Arquivo | O que tem | Ordem |
|---|---|---|
| **manifesto.json** | De onde o conjunto saiu, o que ele tem, o que ficou fora e o resumo | — |
| **itens.jsonl** | Os itens, um por linha: a mensagem, o comentário ou o documento | conversa, posição, código |
| **anotacoes.jsonl** | As leituras de cada pessoa, uma por linha, sem juntar nem decidir | código, item antes da conversa, pessoa, passagem |
| **arbitragens.jsonl** | O que uma terceira pessoa decidiu onde duas leituras divergiram | código |
| **fora.jsonl** | As leituras dos itens não decidíveis, sem o texto ([0103](../decisoes/0103-nao-decidivel-sai-so-pelas-leituras.md)) | código, pessoa, passagem |
| **campanha.json** | O que se declarou antes de anotar, e os sorteios | itens e pessoas pelo código |
| **taxonomia.json** | A versão inteira da taxonomia, com a definição e os exemplos de cada categoria | a do arquivo dela |

## Os itens

```json
{"codigo":"K7QM2XW9ABCD3FGH","conversa":"K7QM2XW9ABCD3FGH","posicao":1,"responde_a":null,"instante":"2019-05-05T08:00:00Z","autor":"PESSOA_1","forma":"conversation","texto":"TEXTO_1","repete":null}
```

- **conversa:** o código do primeiro item dela que está no conjunto. Item sem conversa traz nulo.
- **forma:** `conversation`, `comment` ou `document`.
- **posicao** e **responde_a:** o lugar na conversa e o lugar da mensagem respondida. Um lugar que
  falta é de item que ficou fora.
- **autor:** o marcador de quem escreveu a mensagem, nunca o nome. **texto:** o texto sanitizado.
- **instante:** deslocado ([0102](../decisoes/0102-so-saem-instantes-das-mensagens.md)). Os
  intervalos e a hora do dia são os verdadeiros; a data e o dia da semana, não.
- **repete:** o menor código entre os itens do conjunto com o mesmo conteúdo, quando não é este.

## As leituras

- **alvo:** o item, ou a conversa inteira. **pessoa** é o código dela na campanha, o mesmo em todas
  as leituras; nome não sai.
- **codigo:** o do item, ou o do primeiro item da conversa que está no conjunto.
- **segunda_passagem:** o item voltou para a mesma pessoa, e a leitura só se compara com a primeira
  dela. **independente** é falso nessa e em toda outra leitura de quem já tinha lido o item; na
  concordância entre pessoas só entram as independentes. **com_sugestao** diz que a pessoa viu
  uma sugestão da ferramenta antes de decidir.
- **categorias:** em ordem alfabética, que não diz importância. Quem diz é **principal**. As
  **dimensoes**, cada uma com **eixo** e **valor**, não competem com as categorias.
- **motivo_de_nao_decidir:** o identificador do motivo, que a taxonomia explica.
- **apoio:** os trechos em que a leitura se apoia: o **codigo** do item, o **inicio** e o **fim**,
  em pontos de código Unicode, com o fim fora do trecho. **apoio_no_todo** diz que ela se apoia no
  item inteiro.
- **escopo:** quanto da conversa a pessoa tinha lido: o **primeiro** e o **ultimo** item,
  **itens_lidos** e, em **vizinho_lido**, se leu algum item fora desse intervalo; é nulo
  quando a leitura é do material inteiro.

Apoio e escopo omitem o código de item que não está em arquivo nenhum. A leitura de uma conversa em
que nenhum item sai fica fora do conjunto, e nenhum arquivo a conta.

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

As **regras** são as declaradas antes da primeira leitura:

| Chave | O que declara |
|---|---|
| **forma** | A forma do material |
| **porcentagem_em_par** | Quanto dos itens duas pessoas leem |
| **porcentagem_da_segunda_passagem** e **dias_ate_a_segunda_passagem** | Quanto volta para a mesma pessoa, e depois de quantos dias |
| **porcentagem_minima** | O piso de concordância, que só informa |
| **conta_categorias**, **conta_principal** e **conta_dimensoes** | O que conta como divergência |
| **tolerancia_de_limite** | A diferença aceita no limite de um trecho |
| **credito_parcial** e **distancia** | As funções das medidas |
| **arbitragem** e **parada** | Como se resolve a divergência e quando a campanha para: **all_decided**, com tudo decidido, ou **date**, numa data que não se diz |
| **com_sugestao** | Se a ferramenta sugere categorias |

Em **pessoas**, **codigo** é o de cada uma e **saiu** diz se ela deixou a campanha. Em **itens**,
cada **codigo** sorteado traz **ja_lido_por**, com quem já o tinha lido, e **conteudo_repetido**,
verdadeiro quando outro item da campanha tem o mesmo conteúdo. O outro pode ter ficado fora: então
**repete** é nulo, e o par não aparece no conjunto.

Os **sorteios** vêm na ordem em que aconteceram, e cada um tem a **semente**, o **tipo**,
**refaz_so_com_o_arquivo** e, quando este é falso, o **motivo**:

- **inicial:** refaz-se só com o arquivo quando não falta item sorteado e **pelo_codigo** é
  verdadeiro. Se **pelo_codigo** for falso, a campanha foi sorteada por um número que não sai
  ([0100](../decisoes/0100-codigo-sorteado-por-item.md)).
- **nova_divisao:** nunca se refaz só com o arquivo, porque ela parte das leituras que restavam
  naquele momento, que ele não traz. O inicial continua a se conferir.

**A lista só traz código de item que está em algum arquivo do conjunto.** O não decidível está em
**fora.jsonl** e continua nela. O item sem conteúdo disponível e o que ficou fora pela condição de
uso não aparecem. Dos **itens_sorteados**, **itens_que_faltam** diz quantos são esses, e
**faltam_por_motivo** os agrupa com as palavras do manifesto.

## A taxonomia

É o arquivo que a instalação carregou ([064](064-arquivo-da-taxonomia.md)), com as chaves dele. O
exemplo que apareceu no material não sai: a categoria fica com as listas de exemplos vazias, e
**exemplos_retirados** diz a **categoria** e quantos **exemplos** ela tinha.

## O manifesto

| Chave | O que declara |
|---|---|
| **esquema** | O formato e a versão dele |
| **recorte** | O **dominio**, a versão da **taxonomia**, a **campanha** (pela semente do sorteio inicial), a **condicao_do_contrato**, se **deixa_de_fora_o_mais_restrito**, e as **condicoes_da_mais_restrita** à mais aberta |
| **versoes** | A do **nucleo**, as da **sanitizacao** e do **modelo**, e **itens_sem_modelo_declarado** |
| **itens** | O **total**, os **conteudos_distintos**, **por_forma**, **por_categoria**, e **soma_das_categorias_excede_o_total**, verdadeiro quando há item com mais de uma |
| **periodo_coberto** | A **primeira_mensagem** e a **ultima_mensagem**, deslocadas; nulo se nenhuma tem instante |
| **datas** | O aviso de que as datas foram deslocadas |
| **suficiencia** | De **itens**, de **itens_por_categoria** e da **razao_entre_a_maior_e_a_menor**: o **minimo** ou **maximo** exigido e o **medido** |
| **condicao_de_uso** | A mais restrita entre as dos itens que saem, inteiros ou só pelas leituras |
| **fora** | Quantos **itens** ficaram fora, por **motivo** |
| **anotacoes_de_trecho_fora** | Quantas anotações de trecho não saem |
| **resumo** | O **algoritmo**, o **valor**, sobre o que foi **calculado_sobre**, o que **cobre** e **nao_cobre**, e **como_conferir** |
| **varia_por_entrega** | As chaves que mudam entre duas entregas do mesmo recorte |
| **marca** | O que distingue esta entrega |
| **topo_da_cadeia** | A **sequencia** e o **resumo** do último evento da custódia, sem o instante |
| **selo** | A situação da proteção da cadeia, em palavras |

Um item conta em **itens_sem_modelo_declarado** quando não há versão gravada, e também quando a
versão antiga dele tinha um hífen depois do número, como `nome-3.8.0-dev1`: a passagem para a forma
`nome@versão` não separa o nome dela, e a deixa sem valor.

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
