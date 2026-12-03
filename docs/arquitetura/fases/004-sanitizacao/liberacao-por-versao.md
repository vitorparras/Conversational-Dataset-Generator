# Liberação por versão

> Norma pendente. 2026-12-02. Os números das migrações se fixam quando o PR abre.

O texto do item só sai do banco liberado para a versão de passos que o item guarda; sem a liberação,
o item não esvaziado é retido. Detalha [contratos](contratos.md) e [modelo](modelo-de-dados.md).

## Contratos

**Escrita → liberação → leitura.** A submissão e a reexecução gravam a liberação na transação que
grava o texto, para a versão com que o escreveram, por valores e com o evento item_cleared
(`ContentWriter`, `ItemResanitizer`); a reexecução só libera o item que de fato alterou. Na
submissão, a disputa pela ponta da cadeia refaz a escrita e, esgotadas as tentativas, vira
`CustodyCollisionException` e colisão; na reexecução, devolve o item à fila.

**Retido.** O leitor do sanitizado devolve `Withheld` para o item retido, sem decifrar nada. A
revisão da amostra para no primeiro retido: marcação, achado, aprovação, aceite e recusa por falta
de pseudonimizado dão `Withheld`; a recusa como retido (`SampleRefusals.RefuseWithheldAsync`)
rejeita o lote inteiro, com o motivo sample_item_withheld. A reexecução (fatia E) libera o retido
de lote aceito quando grava o item de novo, com o texto alterado ou idêntico sob outra versão de
passos, e grava a liberação dessa versão. O retido idêntico da versão que guarda não é regravado e
continua retido. Só a reexecução abre o sanitizado do retido, e só o do item que detém, para
comparar: a leitura grava o mesmo evento antes de abrir, e o texto não vai a resposta, tela,
evento, log, exceção nem serviço.

**Tela.** Na revisão, o retido aparece como "Item retido", sem texto nem marcação, e aprovar não é
possível. O primeiro deles tem o botão "Recusar o lote: item retido", e a recusa apaga o material:
o lote precisa ser reenviado. O detalhe do lote conta os itens retidos e diz que só essa recusa o
tira da revisão. Protótipos: `revisao.html` e `lote.html`, em [protótipos](prototipos/index.html).

## Migrações

**`202611261606-item-cleared`.** content.item_cleared guarda, uma linha por item, a versão da lista
de passos para a qual o texto do item está liberado. A linha só se grava na transação que grava o
texto (gatilho item_cleared_with_its_write), e mudar o sanitizado, o pseudonimizado, a versão ou o
rastro a apaga (item_text_change_withholds); os dois gatilhos são ENABLE ALWAYS. A migração não
libera nada: o item gravado antes dela fica retido até a reexecução gravá-lo de novo; o item sem
versão nunca é liberado. A cópia e a restauração levam a tabela, logo depois dos itens.

**`202611261606-item-cleared-custody`.** A liberação se grava pelos valores (domínio, item e
versão), sem ler o texto do item; quem lê o item é o gatilho, que procura o item gravado na mesma
transação. Esse acesso ganha o passo item_cleared, gravado pelo sistema na transação da liberação:
sobre o item, com o motivo content_read e sem referência (custody_event_clearance_shape). O item
sem versão ou que a reexecução não altera fica sem evento; com a cadeia quebrada, nada se grava.

**`202611261606-item-withheld`.** batch_sample_withheld e batch_sample_item_withheld respondem só
sim ou não; batch_sample_step e batch_sample_text dizem o retido antes do item sem pseudonimizado e
não abrem texto dele; batch_passes_no_withheld_item barra o aceite do lote com retido na amostra.

**`202611261607-withheld-refusal`.** A razão review_withheld, da revisão que para no retido, sem
dizer dado pessoal achado nem item sem texto. A guarda da 202611261606 aceita essa recusa só no
primeiro retido da amostra, num lugar que a revisão alcançou, e com o motivo dela.

**`202611261608-withheld-count`.** batch_withheld_count devolve só o número de itens retidos do
lote, não esvaziados, para o detalhe, pelo escopo do sistema, e 0 fora do domínio declarado.

**Limites, para o fim da fase.** O banco não recusa uma liberação sem o seu evento; a auditoria só
a acusa depois. Na submissão, o evento que perde a ponta da cadeia refaz a transação inteira, até
três vezes (custody_event_previous_digest_key), e então dá colisão, sem nada gravado; com
gravações ao mesmo tempo pode haver mais "tente de novo". Na reexecução, o item volta à fila.
