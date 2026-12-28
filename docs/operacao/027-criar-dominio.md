# 027 — Criar domínio

> Operacional. 2026-11-02.

O domínio nasce de um comando só, `./Core.Host create-domain --name <nome>`, rodado pelo operador
com a credencial de dono do banco ([010](010-credencial-de-dono-do-banco.md)), a configuração de
`migrate` ([016](016-migracao-do-esquema.md)) e os três caminhos `MasterKey:` de
[024](024-arquivos-de-custodia-da-chave.md), mais `Taxonomy:Folder`, com o arquivo da taxonomia do
domínio já na pasta ([064](064-arquivo-da-taxonomia.md)). Não há endpoint HTTP para isso. A
[decisão 0045](../decisoes/0045-formato-do-rotulo-de-derivacao.md) exige os rótulos das três
finalidades no arquivo de custódia antes do registro no banco, e a
[guarda da chave](002-guarda-da-chave.md) exige que a cópia de guarda os receba no mesmo ato.

## A ordem fixa

1. **Ponha o arquivo da taxonomia** na pasta de `Taxonomy:Folder`. Faltando o arquivo, ou com
   defeito, nada é gravado: o comando diz o defeito e sai com 19.
2. **Rode o comando.** O id do domínio é o maior id existente mais um. Faltando um rótulo, nada
   é gravado: o comando diz o id que o domínio teria, lista os rótulos que faltam, um por linha
   (`texto-bruto/<id>/v1`, `mapa-reversao/<id>/v1` e `deslocamento-datas/<id>/v1`), e sai com 17.
3. **Acrescente os rótulos** ao arquivo de rótulos e à cópia de guarda, no mesmo ato. Cópia
   atualizada só quanto à chave fica desatualizada em silêncio.
4. **Rode o comando de novo.** Numa transação serializável, ele grava o domínio com esse id, as
   três linhas de `public.derivation_label` e o evento da criação na cadeia; se qualquer uma das
   gravações falhar, nenhuma fica. Sai com 0 e diz o id e a sequência do evento.
5. **Reinicie o servidor**, que lê os rótulos e a taxonomia só na partida. A mesma partida sorteia o
   deslocamento das datas do domínio, uma única vez. Sem ela, a exportação do domínio é recusada.

## O deslocamento das datas

Em toda partida, o servidor procura os domínios sem deslocamento e sorteia um para cada. O sorteio
que grava deixa na cadeia de custódia um evento do sistema sobre o domínio, sem o valor; se a cadeia
não aceita o evento, o deslocamento também não é gravado. O deslocamento sorteado antes da migração
`202612262300-date-shift-drawn-event` fica sem evento, e nenhum é acrescentado depois.

O que já está guardado não muda, e o que não abre continua como está: nenhum outro é sorteado no
lugar. A falha não impede o servidor de subir. Ela vai ao log com o número do domínio, sem valor nem
data, e a exportação daquele domínio segue recusada:

- **"a partida não o garantiu no domínio"**: falta o rótulo `deslocamento-datas/<id>/v<n>`, a
  cadeia de custódia está quebrada ou o banco falhou, conforme o tipo da falha. Domínio anterior ao
  deslocamento ganha o rótulo na [rotação da chave](003-rotacao-da-chave.md). Corrija e reinicie;
- **"falta ou não abre"**: confira se os arquivos de rótulos e de épocas são os desta instalação. Se
  a linha sumiu de um domínio que já produziu uma exportação, restaure a cópia que a tem: nenhum
  outro deslocamento é sorteado;
- **"a chave mestra não foi lida"** ou **"os domínios não foram lidos"**: confira o arquivo da chave
  ou o banco, e reinicie.

## Códigos de saída

- **0**: domínio criado.
- **17**: falta um rótulo no arquivo de custódia.
- **18**: já existe domínio com o nome.
- **19**: arquivo da taxonomia ausente ou com defeito, arquivo de custódia não lido, nome vazio
  ou com espaço nas pontas, cadeia que recusou o evento, ou outra gravação que chegou antes.
  Neste último caso, repetir o comando resolve.
- **26**: o banco não respondeu.
- **78**: faltou o nome, um dos caminhos ou `Taxonomy:Folder`.

Só o 0 grava algo. Dois comandos ao mesmo tempo: um cria e o outro é recusado, e a cadeia fica
íntegra.

## O que fica registrado

O evento da criação tem o sistema como autor e ato administrativo como motivo, porque a credencial
de dono não é uma pessoa. Quem criou o domínio fica em `domain.created_by` e no registro de
auditoria do servidor ([001](001-ambiente.md)), e o nome do domínio nunca entra na cadeia. A saída
do comando não leva o nome do domínio nem chave alguma.
