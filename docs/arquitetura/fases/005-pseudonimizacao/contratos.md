# Contratos entre módulos da fase 5

> Norma pendente. 2026-11-22. Os nomes novos valem como proposta até o plano da fatia.

A rota chama o serviço, nunca o armazenamento ([rota](../../padroes/003-rota.md)). A troca é
domínio puro, numa pasta nova em `core/src/Core.Ingestion`. B muda `/lotes/{id}`; C cria
`/reversao/pedir`, `/reversao/autorizar`, `/reversao/autorizar/{id}`, `/reversao/meus-pedidos` e
`/reversao/meus-pedidos/{id}`; D cria `/reversao/meus-pedidos/{id}/revelar` (GET confirma, POST
revela). Só a `PersonFunctions.Curation` as alcança; id inexistente ou de outro domínio responde
como endereço inexistente.

## Fatia A

**Deslocamento.** A conversão de unidade só acontece em `OffsetConverter`, e `ResponseValidator`
(linhas 54 e 99 a 107) já recusa fim antes do início e trecho fora do texto. A troca recorta só por
`ITextBoundaries`, como o `Sanitizer` (linha 123); a tradução pelo rastro muda a posição, não a
unidade. Sobreposição entre duas ocorrências não é recusa: é fundida, como na fase 4.

**Marcador.** Recebe o referente e o tipo; devolve o que o referente já tem na conversa, ou
sorteia o prefixo do tipo e oito dígitos (PESSOA_48291307) com gerador criptográfico, aceito só se
nenhum domínio usou o número. O referente é o autor, pelo nome que o material traz (`Message`, linha
9), ou o grupo de correferência da menção ([fatia F](fatia-f-correferencia.md)), que dá à menção
ligada ao nome de um autor o marcador dele.

**Datas.** Um deslocamento por domínio, sorteado uma vez em dias inteiros, nunca zero, selado; quem
o lê recebe o valor ou "perdido", nunca um valor adivinhado.

## Fatia B

**Submissão → pseudonimização.** Síncrona, depois da sanitização e antes de gravar o item: recebe o
sanitizado, as ocorrências a pseudonimizar já levadas ao texto novo (`Sanitizer`, linhas 63 e 107)
e, na reexecução, o mapa do item; devolve o pseudonimizado e as entradas do mapa do item. Ocorrência
de outro destino nunca entra no mapa: a troca lança e o lote é rejeitado (pseudonym_of_removed), sem
selar nada, com o evento na cadeia. O registro de falha leva lote, posição do item, passo e motivo,
porque o item ainda não existe.

**Mapa do item.** Um sorteio por conversa, sem abrir mapa de outro item (0057). Na reexecução, a F3
abre o mapa do item, com a leitura registrada antes, e reaproveita cada marcador pelo original e
pelo tipo; numa conversa, um nome sem par abre os mapas das outras mensagens dela, cada um com a
leitura registrada antes, e segue a regra da entrada (0057, emenda de 2026-11-30; 0060).

**Gravador.** `ContentWriter.AddPseudonymizedItemAsync` grava numa transação item, pseudonimizado e
mapa selados e marcadores, ou nada se outro lote tomou um marcador (o do próprio lote vale, 0057);
o banco recusa pseudonimizado sem mapa. `IngestionBatches.AcceptAsync` grava batch_pseudonymized.

## Fatias C e D

**Pedido → autorização → revelação.** Cada ato é uma linha nova e um evento na mesma transação;
nada se atualiza. O evento aponta a linha do ato ([eventos](eventos-da-reversao.md)), que guarda
quem, quando e o escopo; o texto livre do pedido vai selado na linha, não no evento. O estado do
pedido é projeção: pendente, recusado, autorizado até um instante, vencido ou revelado. Quem
autoriza é da Curadoria do domínio e não é quem pediu. Com a cadeia quebrada (`CustodyRefusals`,
linha 27), que é uma só na instalação, nenhum ato é gravado, nem a recusa.

**Revelar.** O GET confirma em página própria; o POST grava revelação e evento e confirma, só então
abre o mapa e responde a identidade sem cache (`ScreenResult`, linha 19). Falha ao gravar não abre.

## Fatia E

**Varredura e registro.** Um inventário das leituras de conteúdo, ao lado do teste, conferido contra
as rotas que `ScreenAccessDeclarationTests` já lê: rota nova fora dele reprova. A redação do núcleo
(`DataClassifications`) e os campos fixos do serviço já existem; a fatia leva a prova à troca.
