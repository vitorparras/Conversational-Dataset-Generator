# 0121 — A arbitragem que escolhe a leitura sem decisão deixa o item não decidível no conjunto

> Decisão substituída por [0123](0123-leitura-sem-decisao-escolhida-conta-igual-no-parecer.md) só
> quanto a como o parecer e o andamento contam o item. 2026-12-30.
> Completa a 0103 quanto a quem é não decidível no conjunto.

## Contexto

Duas pessoas leem um item: uma decide a categoria, a outra registra que não deu para decidir. A
arbitragem escolhe uma das leituras, inteira, e pode escolher a segunda. O parecer e o andamento
contam esse item como divergência resolvida, porque a arbitragem terminou. A
[0103](0103-nao-decidivel-sai-so-pelas-leituras.md) não diz como ele sai no conjunto exportado.

## Decisão

**No conjunto exportado, o item cuja leitura escolhida não decidiu é não decidível, com o motivo
dessa leitura.**

- Vale para ele tudo o que a 0103 diz do não decidível: fora da lista de itens, contado com o
  motivo, e as leituras em **fora.jsonl**, sem o texto.
- Ele não entra em categoria nenhuma, nem nos mínimos e na razão entre categorias.
- A arbitragem sai como foi: **leitura_escolhida** diz de quem é a leitura.
- O parecer e o andamento seguem contando o item como divergência resolvida.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Sair com a categoria da outra leitura | É a leitura que a arbitragem recusou |
| Sair na lista de itens sem categoria | Quem usa o conjunto receberia o texto de um item sem resposta |

## Consequências

- **Piora:** o número de não decidíveis do conjunto pode ser maior que o do parecer da mesma
  campanha. A diferença são os itens desse caso.
- Um pedido aprovado antes, com item desse caso, passa a ser de outro conjunto e precisa ser feito
  de novo.
- As duas leituras já entravam na medida da concordância e continuam nela.

## O que reabre esta decisão

O parecer e o andamento passarem a contar esse item de outra forma.
