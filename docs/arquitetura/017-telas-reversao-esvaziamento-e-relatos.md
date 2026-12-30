# 017 — Telas de reversão, esvaziamento e relatos

> Descrição. 2026-11-04.
> Estado no código: R1 a R3, V1 e U2 estão em `core/src/Core.Host/Screens/`, e as rotas em
> `core/src/Core.Host/Endpoints/`.

Atos que mexem no que o sistema guarda ou revela e que exigem registro: reverter um pseudônimo,
esvaziar um item e decidir um relato de dado pessoal. A reversão é ato de duas pessoas distintas.

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| R1 | Pedir reversão | Curadoria | Pseudônimo nomeado, item, justificativa escrita, o que será feito, por quanto tempo | Submete, um por vez; domínio inteiro é recusado | 5 | #614 (regra #103) |
| R2 | Autorizar reversão | Outra curadoria do domínio | Pedidos pendentes sem identidade, justificativa, prazo | Autoriza ou recusa; pedido próprio é recusado | 5 | #615 (regra #104) |
| R3 | Meus pedidos e entrega | Quem pediu | Estado e validade; a identidade revelada aparece uma vez | Revela | 5 | #616 (regra #105) |
| V1 | Esvaziar item | Curadoria do acervo | Estado do pedido, motivo, quem pediu e quem executou, marca "esvaziado" | Executa o esvaziamento | 3 | #617 (regra #73) |
| U2 | Relatos de dado pessoal | Curadoria | Item, trecho marcado, justificativa, estado; casos acumulados | Confirma ou rejeita; confirmado, substitui o trecho | 7 | #618 (regra #131) |

## Observações

- A R2 é de outra pessoa com curadoria no mesmo domínio, nunca a de quem pediu (#615); o relato
  é decidido pela curadoria, e a auditoria vê só o registro dele (#618).
- Quem autoriza nunca vê a própria proposta, e o pedido aparece sem a identidade
  (requisito 007, [privacidade 007](../privacidade/007-reversao-da-pseudonimizacao.md)).
- O esvaziamento é da [0028](../decisoes/0028-guarda-descarte-e-esvaziamento.md), feito pela
  Curadoria do acervo, como o da #73: a tela aceita só o identificador do item e não
  oferece busca (#617).
- O relato nasce na tela de anotação (N2, em [018](018-telas-anotacao-e-arbitragem.md)); a fila
  é a U2, decidida pela Curadoria ([0085](../decisoes/0085-a-curadoria-decide-o-relato.md)). Nasce
  também do achado da exportação, por quem a aprovou ([010](010-modulo-exportacao.md)).
- Quem relatou não decide, nem para confirmar nem para rejeitar: a página diz que o relato é da
  própria pessoa e que falta uma segunda da Curadoria
  ([0116](../decisoes/0116-ninguem-decide-o-proprio-relato.md)). Na confirmação, basta um relato
  aberto dela no item para que outra pessoa decida todos os dele, e o texto não é aberto.
- A U2 fica em `/relatos`, com abertos, confirmados e rejeitados, do mais antigo ao mais novo. A
  lista e o detalhe não abrem texto: "Abrir o trecho" é um botão, e cada abertura é uma leitura
  registrada. O detalhe não diz quem relatou.
- Rejeitar pede confirmação em página própria, não muda o item e mostra depois quem decidiu. Relato
  decidido não se decide de novo. O de item esvaziado não abre texto e ainda pode ser rejeitado.
- Confirmar também tem página própria e trata o item: mostra o trecho de cada relato aberto dele e
  pede o tipo do marcador ou a rejeição. Só o trecho relatado é trocado, no pseudonimizado, com o
  endereço eletrônico inteiro quando toca um ([006](006-modulo-sanitizacao.md)), e a página mostra o
  que sai. Com dois relatos no mesmo endereço, confirmar um tira o endereço inteiro, mesmo que o
  outro seja rejeitado. A página diz antes quantas anotações de trecho ficam desatualizadas. Relato
  novo ou texto mudado no meio recusa o envio, e a lista volta atualizada.
- A lista dos confirmados traz os casos acumulados por motivo, em número e sem trecho.
- Item com relato confirmado é recusado na reexecução, com motivo próprio no progresso: o bruto
  ainda tem o trecho, e refazer o texto o traria de volta.
- O ato de duas pessoas segue o padrão da [0051](../decisoes/0051-navegacao-gestao-e-relatorio.md).
- Acessibilidade e teste de navegador: #591 e #590.
