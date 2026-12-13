# 029 — Pessoas seguintes: rotas com sessão

> Operacional. 2026-11-03.

Depois da primeira pessoa ([028](028-criar-primeira-pessoa.md)), as demais entram pela tela
`/pessoas/nova`, que cria a pessoa e define a senha inicial, e saem por uma rota que pede sessão.
A senha se repõe pela tela Pessoas, por link de uso único
([0079](../decisoes/0079-reposicao-por-link.md)). Só quem tem a função **Administração técnica**
usa as telas e a rota: a guarda de tela confere a função a cada pedido (política 006) e responde 404
a quem não a tem. O autor de cada evento (`PersonCreated`, `PersonDeactivated` e o
`PersonPasswordSet` da senha inicial) é a pessoa da sessão, nunca o sistema.

| Rota | O que faz | Corpo |
|---|---|---|
| `POST /people/{id}/deactivate` | desativa a pessoa | `{}` |

## O que cada resposta diz

O corpo de cada recusa segue a [060](060-configuracao-do-nucleo.md), na parte das rotas JSON.

- **401**: sem sessão. **404**: sessão de quem não tem a função, como a de uma rota que não
  existe; nada é gravado. **403** só se a função for retirada entre a guarda e o ato.
- **409**: pessoa já desativada ou a **última pessoa ativa com Administração técnica**, que não se
  desativa, porque a instalação ficaria sem quem cria ou repõe pessoas.

Na tela, uma recusa volta ao formulário com o erro no campo (nome fora da regra ou repetido, função
ou senha). Se a pessoa foi criada e a senha não, o aviso diz o id e manda repor a senha pela tela
Pessoas.

## O que fica garantido

- A pessoa desativada perde na hora as sessões abertas, não entra mais, e o que ela assinou na
  cadeia continua dela: desativar não altera nem apaga evento, e a verificação da cadeia segue
  passando ([007](007-verificacao-da-custodia.md)).
- A senha nunca aparece em resposta, log ou evento.
