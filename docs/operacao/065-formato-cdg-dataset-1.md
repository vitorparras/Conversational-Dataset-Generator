# 065 — O formato cdg-dataset/1 do conjunto exportado

> Operacional. 2026-12-30.

O conjunto exportado é um ZIP ([0104](../decisoes/0104-formato-do-conjunto-exportado.md)). Quem o
escreve é o `DatasetWriter`, e este documento diz o que cada arquivo tem, para quem o recebe.

## Como conferir

Numa pasta com o ZIP aberto, `sha256sum -c RESUMOS` confere cada arquivo do conteúdo. O resumo do
conjunto é o SHA-256 do próprio **RESUMOS**, e está no manifesto em **resumo**. Ele não cobre o
manifesto nem o ZIP: a compressão pode dar outros bytes noutra máquina, com o mesmo conteúdo.

Para conferir o arquivo inteiro, com o manifesto, `sha256sum` do ZIP tem de dar o **Resumo do
arquivo** da tela da entrega (`/exportacoes/{id}/entrega`), que é o `arquivo=` do evento
**export_delivered** na cadeia de custódia. O `conteudo=` do mesmo evento é o resumo do conjunto, e
a `marca=` é a do manifesto: ela leva ao pedido, e nele está quem recebe. A cadeia não diz quem é.

O mesmo recorte, com o mesmo estado, dá sempre os mesmos arquivos. Entre duas entregas dele só
mudam, no manifesto, os campos que **varia_por_entrega** nomeia: a marca e o topo da cadeia. A
base legal vem da configuração, e o conjunto sintético, do programa: se um deles muda, o resumo
muda. O arquivo já produzido então não sai, e a tela pede para produzir de novo.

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
| **medidas.json** | A concordância, calculada só com os outros arquivos ([0105](../decisoes/0105-medidas-do-conjunto-exportado.md)) | nome, contagem, de quê |
| **taxonomia.json** | A versão inteira da taxonomia, com a definição e os exemplos de cada categoria | a do arquivo dela |
| **ficha.md** | O que o conjunto é, a base legal declarada, os limites e os usos recomendados, em texto | — |
| **sanitizacao.jsonl** | O conjunto sintético: o que cada etapa da sanitização faz com um texto inventado | a das etapas |

## Os itens

```json
{"codigo":"K7QM2XW9ABCD3FGH","conversa":"K7QM2XW9ABCD3FGH","posicao":1,"responde_a":null,"instante":"2019-05-05T08:00:00Z","autor":"PESSOA_1","forma":"conversation","texto":"TEXTO_1","repete":null}
```

- **conversa:** o código do primeiro item dela que está no conjunto. As partes de um documento se
  juntam do mesmo jeito, pelo código da primeira que está no conjunto. Comentário traz nulo.
- **forma:** `conversation`, `comment` ou `document`.
- **posicao** e **responde_a:** o lugar na conversa e o lugar da mensagem respondida. Um lugar que
  falta é de item que ficou fora. Comentário traz os dois nulos.
- **autor:** o marcador de quem escreveu a mensagem, nunca o nome. **texto:** o texto sanitizado.
- **instante:** deslocado ([0102](../decisoes/0102-so-saem-instantes-das-mensagens.md)). Os
  intervalos e a hora do dia são os verdadeiros; a data e o dia da semana, não. Só mensagem de
  conversa o traz: em comentário e em documento é nulo.
- **repete:** o menor código entre os itens do conjunto com o mesmo conteúdo, quando não é este.

## As leituras

```json
{"alvo":"item","codigo":"K7QM2XW9ABCD3FGH","pessoa":"ZQA-222","segunda_passagem":false,"independente":true,"com_sugestao":false,"categorias":["categoria-a","categoria-b"],"principal":"categoria-b","principal_por_empate":false,"dimensoes":[{"eixo":"eixo-a","valor":"valor-1"}],"motivo_de_nao_decidir":null,"apoio":[{"codigo":"K7QM2XW9ABCD3FGH","inicio":0,"fim":7}],"apoio_no_todo":false,"escopo":{"primeiro":"K7QM2XW9ABCD3FGH","ultimo":"R4TN8YV6JKLM5PQS","vizinho_lido":false,"itens_lidos":4}}
```

As linhas de **fora.jsonl** têm as mesmas chaves. A de quem não decidiu traz as listas vazias:

```json
{"alvo":"item","codigo":"R4TN8YV6JKLM5PQS","pessoa":"ZQB-333","segunda_passagem":false,"independente":true,"com_sugestao":false,"categorias":[],"principal":null,"principal_por_empate":false,"dimensoes":[],"motivo_de_nao_decidir":"motivo-a","apoio":[],"apoio_no_todo":true,"escopo":{"primeiro":"K7QM2XW9ABCD3FGH","ultimo":"R4TN8YV6JKLM5PQS","vizinho_lido":false,"itens_lidos":4}}
```

- **alvo:** `item`, ou `conversa` para a conversa ou o documento inteiro. **pessoa** é o
  código dela na campanha, o mesmo em todas as leituras; nome não sai.
- **codigo:** o do item, ou o do primeiro item da conversa que está no conjunto.
- **segunda_passagem:** o item voltou para a mesma pessoa, e a leitura só se compara com a primeira
  dela. **independente** é falso nessa e em toda outra leitura de quem já tinha lido o item; na
  concordância entre pessoas só entram as independentes. **com_sugestao** diz que o
  rótulo veio de uma sugestão da ferramenta, aceita ou corrigida; quem viu a sugestão e não a
  aproveitou aparece com falso.
- **categorias:** em ordem alfabética, que não diz importância. Quem diz é **principal**. As
  **dimensoes**, cada uma com **eixo** e **valor**, não competem com as categorias.
- **principal_por_empate:** verdadeiro quando a principal veio de um empate, e não da escolha da
  pessoa.
- **motivo_de_nao_decidir:** o identificador do motivo, que a taxonomia explica.
- **apoio:** os trechos em que a leitura se apoia: o **codigo** do item, o **inicio** e o **fim**,
  em pontos de código Unicode, com o fim fora do trecho. **apoio_no_todo** diz que ela se apoia no
  item inteiro. Trecho marcado sobre um texto que mudou depois não sai: apoio vazio com
  **apoio_no_todo** falso pode ser isso.
- **escopo:** quanto da conversa a pessoa tinha lido: o **primeiro** e o **ultimo** item,
  **itens_lidos** e, em **vizinho_lido**, se leu algum item fora desse intervalo; é nulo
  quando a leitura é do material inteiro.

Apoio e escopo omitem o código de item que não está em arquivo nenhum. A leitura de uma conversa ou
de um documento inteiro só entra quando algum item dele está em **itens.jsonl**; o manifesto conta
as outras em **leituras_do_todo_fora**.

## As arbitragens

```json
{"tipo":"arbitragem","codigo":"K7QM2XW9ABCD3FGH","leitura_escolhida":"ZQA-222","nao_decidivel":false,"motivo":"other_does_not_fit","motivo_de_nao_decidir":null}
```

**tipo** é sempre arbitragem, para que ninguém a conte como leitura; as leituras que divergiram
continuam nos outros arquivos. **leitura_escolhida** é o código da pessoa, ou nulo quando
**nao_decidivel**: a arbitragem não escolheu nenhuma. O **motivo** é um destes:

| Valor | Sentido |
|---|---|
| **other_does_not_fit** | A outra leitura não cabe na definição |
| **definition_ambiguous** | A definição é ambígua |
| **other_lacked_context** | Faltou contexto à outra leitura |
| **other** | Outro motivo |
| **neither_fits** | Nenhuma das leituras serve |
| **taxonomy_reason** | O que está em **motivo_de_nao_decidir** |

A arbitragem também pode escolher uma leitura que não decidiu. Aí **nao_decidivel** é falso e
**leitura_escolhida** traz a pessoa, mas o item é não decidível no conjunto
([0121](../decisoes/0121-leitura-sem-decisao-escolhida-pela-arbitragem.md)): está em **fora.jsonl**,
e o motivo está no **motivo_de_nao_decidir** da leitura escolhida, ali mesmo. Para saber se um item
ficou sem categoria, veja se ele está em **fora.jsonl**. O parecer e o andamento da ferramenta
contam esse item como divergência resolvida (#1682), então o manifesto pode contar mais não
decidíveis que eles.

## A campanha e o sorteio

**campanha.json** é um objeto só:

```json
{"regras":{"forma":"conversation","porcentagem_em_par":50,"porcentagem_da_segunda_passagem":25,"dias_ate_a_segunda_passagem":7,"porcentagem_minima":70,"conta_categorias":true,"conta_principal":false,"conta_dimensoes":false,"tolerancia_de_limite":0,"credito_parcial":"jaccard","distancia":"nominal","arbitragem":"third_person_one_reading_or_undecidable_with_reason","com_sugestao":false,"parada":"all_decided"},"sorteios":[{"tipo":"inicial","semente":"0f1e2d3c4b5a69780f1e2d3c4b5a69780f1e2d3c4b5a69780f1e2d3c4b5a6978","refaz_so_com_o_arquivo":false,"motivo":"falta item sorteado"}],"pelo_codigo":true,"itens_sorteados":3,"itens_que_faltam":1,"faltam_por_motivo":[{"motivo":"sem conteúdo disponível","itens":1}],"pessoas":[{"codigo":"ZQA-222","saiu":false},{"codigo":"ZQB-333","saiu":true}],"itens":[{"codigo":"K7QM2XW9ABCD3FGH","ja_lido_por":["ZQB-333"],"conteudo_repetido":false},{"codigo":"R4TN8YV6JKLM5PQS","ja_lido_por":[],"conteudo_repetido":true}]}
```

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

Em **pessoas**, **codigo** é o de cada uma e **saiu** diz se algum item foi
retirado dela antes do encerramento. Quem deixou a campanha sem item a retirar aparece como quem
ficou, e o que acontece com a pessoa depois do encerramento não muda o arquivo. Em **itens**, cada
**codigo** sorteado traz **ja_lido_por**, com quem já o tinha lido, e **conteudo_repetido**,
verdadeiro quando, na abertura da campanha, alguma mensagem do item se repetia no material do
domínio. O outro item pode ser de fora da campanha, ter ficado fora do conjunto ou ser não
decidível: então **repete** é nulo, e o par não aparece no conjunto.

Os **sorteios** vêm na ordem em que aconteceram, e cada um tem a **semente**, o **tipo**,
**refaz_so_com_o_arquivo** e, quando este é falso, o **motivo**:

- **inicial:** refaz-se só com o arquivo quando não falta item sorteado e **pelo_codigo** é
  verdadeiro. Se **pelo_codigo** for falso, a campanha foi sorteada por um número que não sai
  ([0100](../decisoes/0100-codigo-sorteado-por-item.md)). A conta está na
  [008](../arquitetura/008-modulo-anotacao.md).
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

## As medidas

Em **medidas.json**, **como** diz de onde os números vêm, **medidas** traz cada um e
**nao_publicadas** nomeia os que os arquivos não sustentam, com **nome**, **de**, **contagem** e
**motivo**. Toda medida tem as mesmas chaves:

```json
{"nome":"concordancia_principal","de":[],"contagem":"uma_vez","dominio":"DOMINIO_1","taxonomia":"exemplo-1","unidade":"item","funcao":"igualdade","valor":0.8,"numerador":4,"denominador":5,"denominador_de":"itens","itens":5,"pessoas_por_item":[{"pessoas":2,"itens":4},{"pessoas":3,"itens":1}],"fora":{"principal_escolhido_contra_empate":1},"detalhe":{"itens_com_empate":1}}
```

| Chave | O que diz |
|---|---|
| **nome** | Qual é: um dos nomes da tabela de contas |
| **de** | Os códigos da categoria, da dimensão ou das pessoas; lista vazia se é do conjunto todo |
| **contagem** | **uma_vez**: entre os itens de mesmo conteúdo, conta o de menor código entre os lidos por mais de uma pessoa. **todas**: cada item conta. **sem_repetidas**: item de **conteudo_repetido** não entra; é a única das três **consigo** e de **segunda_leitura_que_faltou**, e as outras medidas têm **uma_vez** e **todas**. Em **nao_publicadas**, é nula nas medidas que este formato nunca publica |
| **dominio** e **taxonomia** | O nome do domínio e a versão da taxonomia a que ela se refere |
| **unidade** | Sempre **item** |
| **funcao** | O crédito de um par de leituras: **igualdade**, um ou zero; **jaccard**, as categorias em comum sobre as das duas juntas; nula quando só se conta. É **jaccard** em **concordancia_parcial**, **alfa_de_sobreposicao** e **consigo_parcial**, nula em **itens_medidos**, **troca_de_principal** e **segunda_leitura_que_faltou**, e **igualdade** em todas as outras |
| **valor** | O número, com até seis casas e a metade arredondada para longe do zero; nulo quando não há o que comparar ou o acaso já explica tudo |
| **numerador** | A soma dos créditos, ou a contagem, com o mesmo arredondamento; nulo nos alfas e no kappa, que não são uma divisão simples |
| **denominador** | Por quanto se divide a soma; nos alfas, quantas leituras foram medidas, e no kappa, quantos itens as duas pessoas têm a comparar |
| **denominador_de** | O que o denominador conta: **itens**, **leituras** ou **leituras com a categoria** |
| **itens** | Quantos itens entraram; em **itens_medidos**, quantos foram lidos |
| **pessoas_por_item** | Desses itens, quantos (**itens**) tiveram cada número de **pessoas** com leitura independente, contadas todas, também no kappa; nas três **consigo** e em **segunda_leitura_que_faltou**, sempre 1 |
| **fora** | O que não entrou nela, por motivo; vazio nas medidas que não estão na tabela de **fora** |
| **detalhe** | O que o número sozinho esconderia; vazio nas medidas que não estão na tabela de **detalhe** |

Entre pessoas, entram as leituras de **anotacoes.jsonl** e **fora.jsonl** com **independente**
verdadeiro e **alvo** item. Um item se mede quando tem ao menos duas e todas decidiram. O crédito
de um item é a média dos pares de leituras dele.

| Medida | Conta |
|---|---|
| **itens_medidos** | Itens medidos sobre itens lidos, que são os de ao menos uma leitura independente |
| **concordancia_total** e **concordancia_parcial** | Média do crédito dos itens, por igualdade do conjunto de categorias e por jaccard |
| **concordancia_principal** | Média da igualdade da principal, só nos pares com o mesmo **principal_por_empate** |
| **concordancia_por_dimensao** | Média da igualdade do valor, nos itens em que todas as leituras têm um |
| **alfa_uniforme** e **alfa_de_sobreposicao** | Um menos a discordância observada sobre a do acaso. A observada é a média de um menos o crédito do item, com peso igual às leituras dele. A do acaso é a média de um menos o crédito entre todos os pares de leituras medidas. A função é a igualdade no primeiro e jaccard no segundo |
| **kappa_por_par** | Nos itens que duas pessoas leram, com o mesmo **principal_por_empate**: a concordância observada da principal menos a do acaso, sobre um menos a do acaso. A do acaso soma, por categoria, o produto das proporções de uso das duas |
| **concordancia_por_categoria** e **concordancia_por_pessoa_e_categoria** | Para cada leitura com a categoria, a parte das outras leituras do item que também a tem; a média delas |
| **troca_de_principal** | Itens com ao menos um par de leituras de mesmo **principal_por_empate** em que as principais são as duas categorias de **de**, uma de cada pessoa, sobre os itens de **concordancia_principal** |
| **consigo_total**, **consigo_parcial** e **consigo_principal** | As três primeiras concordâncias, entre a primeira leitura de uma pessoa e a **segunda_passagem** dela, com as leituras de **anotacoes.jsonl** e de **fora.jsonl**, nos itens sem **conteudo_repetido**. A primeira leitura só se compara quando **independente** é verdadeiro nela; as outras contam em **sem_a_primeira_leitura** |
| **segunda_leitura_que_faltou** | Dos itens que o sorteio inicial mandou voltar para a pessoa, quantos não têm **segunda_passagem**. Só sai quando o sorteio se refaz. O item recebido numa **nova_divisao** nunca volta e não conta para quem o recebeu; o que a pessoa que saiu não releu conta para ela |

Sem nada a comparar, a medida que sai tem **denominador** zero e **valor** nulo. Quais saem:

| Medida | Quando sai |
|---|---|
| **itens_medidos**, **concordancia_total**, **concordancia_parcial**, **concordancia_principal** e os dois alfas | Sempre |
| **concordancia_por_dimensao** e **concordancia_por_categoria** | Para cada dimensão e cada categoria da taxonomia, usada ou não |
| **kappa_por_par** | Para cada par de pessoas com ao menos um item medido em comum, mesmo que em todos o **principal_por_empate** seja diferente entre elas |
| **concordancia_por_pessoa_e_categoria** | Para cada categoria que a pessoa usou em item medido |
| **troca_de_principal** | Para cada duas categorias trocadas em ao menos um item |
| As três **consigo** | Para cada pessoa com ao menos uma **segunda_passagem** |
| **segunda_leitura_que_faltou** | Para cada pessoa a quem o sorteio inicial mandou voltar algum item |

As chaves de **fora** contam itens, salvo onde se diz outra coisa:

| Medida | Chave | O que conta |
|---|---|---|
| **itens_medidos** | **uma_leitura_so** | Os de uma leitura independente só, tenha ela decidido ou não |
| **itens_medidos** | **outra_ocorrencia_conta** | Dos lidos por mais de uma pessoa, os que dão lugar a outro de mesmo conteúdo; zero em **todas** |
| **itens_medidos** | **sem_decisao** | Dos que restam, os em que alguém não decidiu. Estes três e o **numerador** somam o **denominador** |
| **itens_medidos** | **leituras_da_conversa_inteira** | As leituras independentes de **alvo** conversa, e não itens |
| **concordancia_principal** | **principal_escolhido_contra_empate** | Os itens medidos sem nenhum par de leituras com o mesmo **principal_por_empate** |
| **kappa_por_par** | **principal_escolhido_contra_empate** | Os itens medidos que as duas pessoas leram, com **principal_por_empate** diferente entre elas |
| **concordancia_por_dimensao** | **sem_valor** | Os itens medidos em que ao menos uma leitura não tem valor na dimensão |
| As três **consigo** | **conteudo_repetido** | As segundas passagens da pessoa em itens de **conteudo_repetido** |
| As três **consigo** | **sem_a_primeira_leitura** | Dos outros, os de segunda passagem cuja primeira leitura tem **independente** falso ou não está no conjunto |
| As três **consigo** | **sem_decisao** | Os que têm as duas leituras, e uma delas ao menos não decidiu |
| As três **consigo** | **principal_escolhido_contra_empate** | Os de duas leituras decididas com **principal_por_empate** diferente; só em **consigo_principal**, e zero nas outras duas |

As de **detalhe**:

| Medida | Chave | O que diz |
|---|---|---|
| **concordancia_principal** | **itens_com_empate** | Dos itens do **denominador**, os em que alguma leitura tem **principal_por_empate** verdadeiro |
| **alfa_uniforme** e **alfa_de_sobreposicao** | **discordancia_observada** e **discordancia_ao_acaso** | As duas parcelas da conta; nulas quando nenhum item foi medido |
| **kappa_por_par** | **concordancia_observada** e **concordancia_ao_acaso** | As duas parcelas da conta; nulas quando não há item a comparar |
| **kappa_por_par** | **peso_da_categoria_mais_usada** | Nos itens do **denominador**, juntas as principais das duas pessoas: quantas são da categoria mais usada, sobre o total delas, que é o dobro dos itens. Quanto maior, mais o acaso derruba o kappa; nulo quando não há item a comparar |

Quando um item de **fora.jsonl** tem **conteudo_repetido**, os arquivos não dizem de qual item é o
conteúdo. A medida de contagem **uma_vez** que mudaria com isso vai para **nao_publicadas**. Para
saber quais mudariam:

1. Tome os itens de **conteudo_repetido** com duas ou mais leituras de **independente** verdadeiro e
   junte os de mesmo conteúdo, que é o código em **repete** ou, sem ele, o do próprio item.
2. Ponha os conteúdos na ordem do menor código entre os itens juntados. O primeiro da lista fica
   sempre.
3. Dos outros, ache o primeiro que é de um item de **fora.jsonl**; se o primeiro da lista já é,
   comece no segundo. Tire todas as leituras dos itens desse conteúdo e dos seguintes. Se
   nenhum é de lá, todas as medidas saem.
4. Refaça as medidas. A que dá o mesmo em todas as chaves é publicada; a que muda, ou deixa de sair,
   não é.

Três nomes só aparecem em **nao_publicadas**, com **contagem** nula, porque nenhum conjunto deste
formato os sustenta:

| Nome | Quando aparece | Por que não sai |
|---|---|---|
| **concordancia_da_fronteira_do_trecho** | Sempre | O conjunto traz os trechos de apoio de cada leitura, e não o trecho anotado |
| **concordancia_sem_as_sugestoes_aceitas** e **destino_das_sugestoes** | Quando **com_sugestao** é verdadeiro nas **regras** da campanha | O conjunto diz se o rótulo veio de uma sugestão, e não se ela foi aceita ou corrigida |

## A ficha

**ficha.md** só tem frases fixas, contas feitas sobre os outros arquivos, o nome do domínio, a
versão da taxonomia e a base legal, que a instalação declara em `Export:LegalBasis`
([060](060-configuracao-do-nucleo.md)). A ferramenta imprime os três como foram declarados e não os
confere. Fora deles, a ficha não traz nome de pessoa, de instituição nem de fonte.

O nome do domínio é texto livre, escolhido ao criá-lo ([027](027-criar-dominio.md)), e a versão da
taxonomia é o nome que o arquivo dela declara. Não ponha em nenhum dos dois nome de instituição nem
de pessoa: eles saem também no manifesto e em **medidas.json**, e a ferramenta não reconhece um nome
ali.

## O conjunto sintético

**sanitizacao.jsonl** é igual em toda exportação da mesma versão do programa:

```json
{"regra":"destinos","entrada":"Passei na Prefeitura agora cedo.","ocorrencias":[{"inicio":10,"fim":20,"tipo":"LOCATION","classe":"NOUN","funcao":"obl"}],"saida":"Passei na [dado] agora cedo."}
```

- **regra:** o nome da etapa. Cada etapa tem ao menos um caso, e só ela muda aquele texto. Em
  `identificadores` há ao menos um caso para cada marcador que ela escreve. Se uma etapa do programa
  não tem caso, a exportação é recusada.
- **ocorrencias:** o que o serviço de linguagem acha na entrada, em pontos de código Unicode, com o
  fim fora do trecho. Só `destinos` depende dele.
- **saida:** o texto esperado, escrito à mão.

Os valores são inventados e parecem dado pessoal de propósito. O documento, o telefone e o e-mail
são também inválidos: o dígito verificador está errado, o DDD 00 não existe, o domínio `.invalid` é
reservado ([RFC 2606](https://www.rfc-editor.org/rfc/rfc2606), 1999) e o `.invalid2` é inventado.

Quem recebe confere regra a regra. Com o programa na versão de
**sanitizacao_do_conjunto_sintetico**, no manifesto, cada entrada tem de dar a sua saída. Sem o
serviço de linguagem, usam-se as **ocorrencias** escritas. Com ele, dá para conferir também se são
essas as que ele acha.

A pseudonimização não está neste arquivo. Ela é a que troca os nomes de pessoas por marcadores, e
quem recebe **não a refaz**: ela depende do mapa de reversão, que nunca sai.

## O manifesto

| Chave | O que declara |
|---|---|
| **esquema** | O formato e a versão dele |
| **recorte** | O **dominio**, a versão da **taxonomia**, a **campanha** (pela semente do sorteio inicial), a **condicao_do_contrato**, se **deixa_de_fora_o_mais_restrito**, e as **condicoes_da_mais_restrita** à mais aberta |
| **versoes** | A do **nucleo**, as da **sanitizacao** e do **modelo** com que os itens foram tratados, a **sanitizacao_do_conjunto_sintetico**, quantos itens são **itens_de_outra_sanitizacao**, diferente dessa, e **itens_sem_modelo_declarado** |
| **itens** | O **total**, os **conteudos_distintos**, **por_forma**, **por_categoria**, e **soma_das_categorias_excede_o_total**, verdadeiro quando há item com mais de uma |
| **periodo_coberto** | A **primeira_mensagem** e a **ultima_mensagem**, deslocadas; nulo se nenhuma tem instante |
| **datas** | O aviso de que as datas foram deslocadas |
| **suficiencia** | De **itens**, de **itens_por_categoria** e da **razao_entre_a_maior_e_a_menor**: o **minimo** ou **maximo** exigido e o **medido** |
| **condicao_de_uso** | A mais restrita entre as dos itens que saem, inteiros ou só pelas leituras |
| **fora** | Quantos **itens** ficaram fora, por **motivo** |
| **anotacoes_de_trecho_fora** | Quantas anotações de trecho não saem |
| **apoios_fora** | Quantos trechos de apoio não saem, por estarem marcados sobre um texto que mudou depois |
| **leituras_do_todo_fora** | Quantas leituras de uma conversa ou de um documento inteiro não saem, por nenhum item dele estar em **itens.jsonl** |
| **comparacao** | Quando algo ficou fora, o aviso de que quem produziu e quem recebe comparam números e procedimento, e não o material; nulo quando nada ficou |
| **medidas_nao_publicadas** | A lista **nao_publicadas** de **medidas.json** |
| **resumo** | O **algoritmo**, o **valor**, sobre o que foi **calculado_sobre**, o que **cobre** e **nao_cobre**, e **como_conferir** |
| **varia_por_entrega** | As chaves que mudam entre duas entregas do mesmo recorte |
| **marca** | O que distingue esta entrega: 12 consoantes sorteadas |
| **topo_da_cadeia** | A **sequencia** e o **resumo** do último evento da custódia quando o manifesto foi escrito, sem o instante. A cadeia ainda ganha eventos até a entrega, que é gravada depois |
| **selo** | A situação da proteção da cadeia, em palavras, conforme a configuração da instalação |

Um item conta em **itens_sem_modelo_declarado** quando não há versão gravada, e também quando a
versão antiga dele tinha um hífen depois do número, como `nome-3.8.0-dev1`: a passagem para a forma
`nome@versão` não separa o nome dela, e a deixa sem valor.

**por_categoria** traz toda categoria da taxonomia, na ordem dela, e se refaz com os arquivos. Só
contam os itens de **itens.jsonl** e, de cada um, as leituras de **alvo** `item` com
**segunda_passagem** falsa:

- **O item está em arbitragens.jsonl:** conta nas categorias da leitura da pessoa em
  **leitura_escolhida**, e só nelas.
- **O item não está lá:** conta em cada categoria que alguma dessas leituras traz. Não há voto de
  maioria.

O item conta uma vez em cada categoria, seja ela a principal ou não. A que fica dentro de outra
conta só nela mesma, e não na de cima.

Em **suficiencia**, o **medido** de **itens_por_categoria** é o da categoria com menos itens, e o da
razão é o da maior dividido por ele, com até seis casas.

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
