# 030 — O selo na instalação com selo manual

> Operacional. 2026-11-04.

Na instalação que declarou o selo `Manual`, ninguém envia o selo por ela: quem opera o guarda fora
do alcance da base. A verificação que o usa está em [007](007-verificacao-da-custodia.md). Quem
opera faz tudo pela tela, em **Custódia, Selo** (`/custodia/selo`, só para a Administração
técnica); as rotas abaixo continuam, com a mesma lógica, para quem integra por programa:

- **Emitir selo** mostra o texto do selo, com a frase "Guarde este texto onde quem controla a base
  não alcance". O texto vai no corpo da resposta, nunca no endereço nem no registro, e só aparece
  nessa resposta.
- **Confirmar selo** recebe o texto guardado em "Selo guardado" e grava o evento. Um selo alterado
  volta com o motivo ao lado do campo, e o que foi digitado fica no campo.
- Fora da situação `Manual`, a tela diz que o núcleo envia o selo sozinho e não oferece a ação.
  Quem não é da Administração técnica recebe a mesma 404 de um endereço que não existe.

O fluxo das rotas é este, com a sessão de quem opera:

1. `GET /custody/seal` emite o selo do topo atual, em texto, para imprimir ou copiar. Não grava
   nada. Guarde o texto onde quem controla a base não alcance.
2. `POST /custody/seal/confirmation`, com `{"seal": "<texto do selo>"}`, grava o evento do selo
   na cadeia, em nome da pessoa da sessão, só se a cadeia tiver aquele evento com o resumo que o
   selo traz. Selo alterado, ou de uma sequência que a cadeia não tem, recebe 409 com o motivo e
   nada é gravado; texto que não é selo recebe 400. Corpo acima de 1 KiB recebe 413.
3. A verificação (`GET` e `POST /custody/verification`) traz o aviso `warning` quando nenhum selo
   foi registrado ou quando o último tem mais de 7 dias. O aviso diz a quem pedir (a administração
   técnica) e leva à tela Custódia, em Selo; não cita rota, porque quem opera não chama rotas. O
   `/status` traz o mesmo aviso, em `sealWarning`, só com sessão de Administração técnica ou
   Auditoria (sem sessão, só `alive` e `ready`), atualizado a cada verificação periódica e logo
   após cada confirmação; a data do selo e o selo ficam atrás da sessão. Repita o fluxo a cada
   semana: o selo antigo cobre a cadeia só até a data dele, e o que entrou depois vale pela
   coerência dos elos, não pela integridade.

Nas instalações `External` e `Internal` essas duas rotas respondem 409: o núcleo envia o selo
sozinho, uma vez por dia, e um selo gravado à mão diria que o destino guarda o que não guarda.

## O identificador da instalação

Todo selo que o núcleo emite leva o `Custody:InstallationId`, em qualquer situação do selo. É um
UUID, não é segredo e fica fora do banco. Gere um só, na instalação ou ao atualizar para esta
versão, e mantenha o mesmo ao restaurar uma cópia ou trocar de máquina: com outro, os selos já
guardados aparecem como de outra instalação. Um selo guardado antes do identificador continua
aceito, com o aviso de que não diz de onde veio.

O código do selo vem de uma chave derivada da chave mestra. Depois da troca da chave mestra
([003](003-rotacao-da-chave.md)), os selos guardados passam a sair como não autênticos:
emita e guarde um selo novo logo em seguida. Selo desta instalação, com código que confere, que a
cadeia não sustenta grava a verificação como falha e bloqueia a escrita
([009](009-incidente-cadeia-quebrada.md)); o selo de antes de uma restauração registrada que conta
eventos que a cópia não tinha só avisa. Quem tem acesso de dono ao banco pode forjar um evento
`restored` e rebaixar assim a falha a aviso; isso é inerente a essa exceção. Na resposta do
`POST /custody/verification`, `passed` fala só dos elos; `blocked: true` diz que a escrita está
bloqueada, pelo selo (motivo em `seal.outcome`) ou pelos elos, mesmo com `passed: true`.

## Como o envio dos outros selos é provado

O certificado recusado é provado com um servidor TLS local e o handler real do envio. O tempo
esgotado não: o limite do pedido é de 30 segundos, fixo em `SealDelivery`, e encurtá-lo para um
teste abriria um gancho de teste na produção. Esse caso fica com o dublê, que lança a exceção.
