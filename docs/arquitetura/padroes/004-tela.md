# Tela

> Norma vigente. 2026-11-23.

Componente Razor que a rota entrega dentro da moldura comum das telas. Vive em
`core/src/Core.Host/Screens`.

## Exemplar

`core/src/Core.Host/Screens/PasswordScreen.razor`.

- A tela só desenha: recebe por `[Parameter]` o que mostrar e não chama serviço, banco nem sessão.
- O que pode dar errado é uma enumeração fechada da própria tela (`Problem`, linhas 31 a 38), e cada
  valor tem um lugar fixo: o erro de campo vai no `Error` do `Field`, a falha geral num `Notice` de
  tom `Error` no topo do formulário (linhas 6 a 16).
- Os nomes dos campos e o título são constantes da tela (linhas 40 a 47), que a rota e o teste usam;
  nenhum texto de campo se repete fora dela.
- Peças comuns em vez de HTML solto: `Field`, `Button`, `Notice`. Formulário com `novalidate`,
  `autocomplete` correto em cada campo (linhas 11, 13 e 15) e aviso de espera pelo componente
  WaitNotice, ligado por `data-wait` (linhas 5 e 17).
- O texto ao usuário é português, diz o que aconteceu e o que fazer, e não revela o que não deve
  (uma só mensagem para senha errada e para espera, comentário da linha 30).

## Usabilidade e visual

Tela nova, a partir da fase 5, segue a [0058](../../decisoes/0058-padrao-de-usabilidade-e-visual.md):

- Título de até cinco palavras; abaixo dele, no máximo uma linha de situação (até 90 caracteres).
  Sem parágrafo explicativo; regra de negócio vai num recolhido "Como funciona" (no exemplar,
  linhas 23 a 27).
- Um `Button` principal por tela; os outros, secundário ou link, depois dele; perigo só para o que
  não se desfaz. O tipo de cada botão é escolhido na tela.
- O secundário (quem fez e quando, detalhe do registro, filtro de lista curta) vai recolhido.
- Nada de painéis seguidos; situação de registro é marca, e aviso é só retorno de ação, numa frase.
- Nenhum rótulo diz "(obrigatório)"; o campo obrigatório é anunciado só ao leitor de tela. Mais de
  um campo, todos obrigatórios: "Todos os campos são obrigatórios." uma vez, acima deles; misto:
  "(opcional)" no rótulo do opcional; um campo só: nada. Dica só quando o formato não é óbvio.

`screens.css` fica como está. As classes que os protótipos da fase 5 propõem (recolhido, linha de
situação, lista em linhas) entram como componente quando a fatia de tela precisar delas. O PR de
tela traz capturas em 390x844 e 1366x768, no tema do sistema; quem revisa confere nelas estas
regras e a primeira dobra ([022](../022-revisao-manual-de-acessibilidade.md)). As capturas que os
testes de navegador tiram ficam por 7 dias no anexo `telas-<tentativa>` da execução de
`.github/workflows/verify-code.yml`, na página dela no GitHub.

## Princípio

Separação entre apresentação e decisão: a rota ([003](003-rota.md)) decide o estado e a tela o
mostra, o que deixa a tela testável por renderização e a regra testável sem navegador. Os padrões
comuns de navegação, formulário, confirmação e acessibilidade são da
[0051](../../decisoes/0051-navegacao-gestao-e-relatorio.md).

## Proibido

- Estado de falha como vários `bool` soltos ou texto livre; as telas de hoje variam entre formatos.
  Tela nova usa uma enumeração como `Problem`.
- Aviso de resultado por cookie em tela nova: o retorno de um POST bem-sucedido é marca no endereço,
  por `core/src/Core.Host/Endpoints/ProvenNotice.cs`, com a prova de que o aviso é da pessoa.
  Endereço digitado, ou de outra pessoa, não mostra o aviso.
- Nome de pessoa, valor de configuração ou segredo no HTML que não é o próprio campo da pessoa.
- Aviso de espera como parágrafo `class="wait"` escrito na tela: o jeito único é o componente
  `core/src/Core.Host/Screens/WaitNotice.razor` (#818), que gera o mesmo HTML num só lugar. O
  teste `WaitNoticeTests` barra o parágrafo solto.
