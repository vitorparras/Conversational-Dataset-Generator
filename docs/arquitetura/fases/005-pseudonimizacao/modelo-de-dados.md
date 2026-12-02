# Modelo de dados da fase 5

> Norma pendente. 2026-11-22. Os nomes são provisórios: o instante do nome se fixa quando o PR abre.

As migrações novas são datadas ([0054](../../../decisoes/0054-teto-por-fatia-e-migracao-por-data.md),
item 2) e vêm depois da última do main, a sanitization-rerun da fase 4. Cada passo novo da
cadeia refaz a lista de passos, de motivos, de tipos de item e as formas, como aquela fez
(`core/src/Core.Persistence/Migrations/Sql/202611201200-sanitization-rerun.sql`, linhas 99 a 140).
O evento só aponta a linha (tipo e id do item); o que o ato diz fica na linha. As fatias E, F1
e F2 não têm migração. A 202611261605 traz a razão review_refused, da revisão sem pseudonimizado.
A 202611261607 traz a razão review_withheld, da revisão que para no item retido. A 202611261608 traz
batch_withheld_count, só o número de itens retidos do lote, não esvaziados, para o detalhe; pelo
escopo do sistema e 0 fora do domínio declarado.

## Fatia A

**`date-shift`.** content.date_shift, uma linha por domínio, como as outras tabelas de conteúdo: o
deslocamento selado com a finalidade nova deslocamento-datas e a chave da linha (0049), e quando foi
sorteado. A linha nunca muda (SELECT e INSERT, sem UPDATE nem DELETE), e um índice único por domínio
faz o segundo sorteio perder para o primeiro. A finalidade nova entra em `LabelPurpose` e nos
rótulos de cada domínio (0013). Não é única entre domínios (fatia A, #108 CA-3).

## Fatia B

**`pseudonymization`.** content.marker_in_use (marcador e tipo, único na instalação) e
content.item_marker (item, marcador único e se é o autor), sob a política da 0006: o índice único
recusa o número usado, sem ler outros domínios. Em claro (0003, linha 21). O marcador nunca sai de
marker_in_use (CE006); em item_marker, um marcador novo ao item entra só se ganho na mesma transação
(0057), e a linha sai só com item_emptied, item_resanitized ou o lote rejeitado (CE005).
pseudonymized_text passa a bytea selada com a chave do item, `protected:texto-bruto` (0030, l. 24).
O banco não lê o selado: a restrição adiada pseudonymized_needs_map exige no commit o mapa do item
na mesma transação, e o gatilho do lote exige batch_pseudonymized no aceite. No lote aberto, gatilho
e tela leem pelo escopo do sistema (batch_holds_pseudonymized, batch_marker_counts).

Passos novos: batch_pseudonymized, um por lote aceito com item pseudonimizado, na transação do
aceite, após o primeiro item; o motivo pseudonym_of_removed rejeita o lote se entra outro destino.
Um reversal_entries_read por mapa lido; a amostra lê sob pseudonymized_text_read, mesmo com a cadeia
quebrada (#939). Esvaziar zera o mapa (0010:21) e apaga os marcadores; reexecutar a B só os guarda.
O item pseudonimizado com versão é liberado depois dos marcadores, na mesma transação, com o evento
item_cleared (004, Liberação por versão).

**F3, `pseudonymization-wiring`.** marker_in_use ganha o lote; item_marker é único (item, marcador).
Marcador novo: sorteio da transação ou lote do item (0057). item_resanitized exige pseudonimizado e
mapa novos e esvazia o anterior (UPDATE só dessas colunas); pseudonym_without_pair recusa o sem par.
Filtrar o gatilho por item_text afrouxaria o 006; marker_in_use_once e a checagem do lote bastam.

## Fatia C

**`reversal-request`.** content.reversal_request (item, marcador, quem pediu e quando, prazo pedido
de 1 a 365 dias; o porquê e o uso selados com a finalidade do mapa e a chave da linha) e
content.reversal_authorization (pedido, quem autorizou, quando e até quando), sem UPDATE nem DELETE.
Um gatilho recusa quem autoriza igual a quem pediu, prazo no passado ou além do último dia do
pedido, em UTC (202611261603), e segunda autorização em vigor. Passos, tipos e o que cada evento
aponta: [eventos da reversão](eventos-da-reversao.md); a R2 lê o texto por `ProtectedContentReader`.

## Fatia D

**`reversal-revelation`.** content.reversal_revelation: a autorização, única, e quando. Uma linha
por autorização é o uso único, sem UPDATE nem DELETE. Os passos reversal_revealed e reversal_denied,
em [eventos da reversão](eventos-da-reversao.md). Nenhuma coluna guarda o valor revelado.

## O que não muda

O bruto, o sanitizado, o rastro e as ocorrências não mudam. As datas do acervo ficam como vieram: o
deslocamento só se aplica na exportação, da fase 9.
