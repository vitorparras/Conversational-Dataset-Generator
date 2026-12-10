# 029 — Pessoas seguintes: rotas com sessão

> Operacional. 2026-11-03.

Depois da primeira pessoa ([028](028-criar-primeira-pessoa.md)), as demais entram pela tela
`/pessoas/nova`, que cria a pessoa e define a senha inicial, e saem e trocam de senha por duas rotas
que pedem sessão. Só quem tem a função **Administração técnica** usa a tela e as rotas: a guarda de
tela confere a função a cada pedido (política 006) e responde 404 a quem não a tem.
O autor de cada evento (`PersonCreated`, `PersonDeactivated`, `PersonPasswordSet`) é a pessoa da
sessão, nunca o sistema.

| Rota | O que faz | Corpo |
|---|---|---|
| `POST /people/{id}/deactivate` | desativa a pessoa | `{}` |
| `PUT /people/{id}/password` | repõe a senha | `{"password"}` |

## O que cada resposta diz

O corpo de cada recusa segue a [060](060-configuracao-do-nucleo.md), na parte das rotas JSON.

- **401**: sem sessão. **404**: sessão de quem não tem a função, como a de uma rota que não
  existe; nada é gravado. **403** só se a função for retirada entre a guarda e o ato.
- **400**: a senha fora da regra vem nomeada em `field` (`senha`), com o motivo em `detail`.
- **409**: pessoa já desativada ou a **última pessoa ativa com Administração técnica**, que não se
  desativa, porque a instalação ficaria sem quem cria ou repõe pessoas.

Na tela, uma recusa volta ao formulário com o erro no campo (nome fora da regra ou repetido, função
ou senha). Se a pessoa foi criada e a senha não, o aviso diz o id, e a senha se define pela rota
`PUT`.

## O que fica garantido

- A pessoa desativada perde na hora as sessões abertas, não entra mais, e o que ela assinou na
  cadeia continua dela: desativar não altera nem apaga evento, e a verificação da cadeia segue
  passando ([007](007-verificacao-da-custodia.md)).
- Repor a senha de uma pessoa encerra as sessões que ela tinha abertas.
- A senha nunca aparece em resposta, log ou evento.
