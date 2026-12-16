# 014 — Telas de entrada, sessão e conta

> Descrição. 2026-11-04.
> Estado no código: as telas estão em `core/src/Core.Host/Screens/`
> ([0052](../decisoes/0052-montagem-das-telas.md)), e a E3 é um aviso na página da E1 (#493).
> As rotas estão em `core/src/Core.Host/Endpoints/`.

Telas que toda pessoa usa, qualquer que seja a função. Seguem os padrões da
[0051](../decisoes/0051-navegacao-gestao-e-relatorio.md) e o [índice](013-mapa-de-telas.md).

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| E1 | Entrada | Toda pessoa | Nome e senha; a mesma recusa para nome inexistente e senha errada; retardo; "cadastro vazio" com o caminho para a E6 | Envia a entrada | 3 | #592 |
| E2 | Saída | Toda pessoa | Botão no cabeçalho | Encerra a sessão no servidor | 3 | #593 |
| E3 | Sessão vencida | Toda pessoa | Aviso e retorno à entrada, depois ao ponto de origem, sem perder o submetido | Reentra e retoma | 7 | #493 |
| E4 | Cabeçalho e navegação | Toda pessoa | Só o que a função e o domínio concedem; lista vazia, não erro; seletor de domínio | Navega | 3 | #594 |
| E5 | Avisos | Toda pessoa | Concessão a vencer, senha reposta que encerrou sessões, domínio somente leitura | Marca como lido | 3 | #595 |
| E6 | Primeira pessoa | Quem tem o código do servidor | Código, nome e senha; com alguém cadastrado, o endereço não existe | Cria a primeira pessoa da administração técnica | 5 | #759 |
| C1 | Minha conta | Toda pessoa | Função, concessões por domínio, finalidade e prazo, vencidas; e-mail opcional, visível só a ela e à administração | Só leitura | 3 | #596, #635 |
| C2 | Trocar a própria senha | Toda pessoa | A senha atual e a nova | Troca e encerra as outras sessões | 3 | #597 |
| C3 | Minhas sessões | Toda pessoa | Sessões abertas: início e última atividade | Encerra uma ou todas | 3 | #598 |
| C4 | Definir a senha pelo link | Toda pessoa | Campo da senha nova, aberto por um link de uso único; link usado, vencido ou substituído recebe a recusa uniforme | Define a senha, e o link deixa de valer | 6 | #600 |

## Observações

- O retorno é da E1. Sem sessão viva, o portão leva a página pedida à entrada com o caminho e a
  consulta dela; depois da entrada, o navegador volta a eles com GET, e um formulário enviado
  depois do vencimento nunca é repetido. Só vale caminho deste servidor: uma barra no início, sem
  outra barra nem barra invertida em seguida. Quem ainda traz a sessão vencida lê "Sua sessão
  venceu: entre de novo para voltar aonde estava.", ou só "Sua sessão venceu: entre de novo." quando
  não há caminho de volta; sessão encerrada por outro meio não mostra o aviso, e abrir a entrada não
  conta como uso da sessão. O servidor lembra o vencimento por sete dias, só em memória. O
  que foi gravado antes continua gravado.
- A recusa da E1 é a mesma para toda falha (requisito 017) e conta no retardo da
  [0048](../decisoes/0048-retardo-da-entrada.md); a sessão é a da
  [0029](../decisoes/0029-identidade-e-sessao.md).
- A troca da própria senha (C2) não estava documentada: a 0029 previa só a reposição
  administrativa, que é a tela A2 de [015](015-telas-administracao-tecnica.md), por link temporário.
- A lista de avisos vem vazia para quem não tem concessão, nunca como erro.
- A C1 lista todas as concessões da pessoa, vigentes, vencidas e revogadas, com domínio,
  função, último dia, finalidade, termo e situação em palavras; sem concessão, a lista vazia não
  sugere nada. Só leitura: renovar e revogar são da curadoria.
- O aviso de concessão a vencer vai, uma vez por concessão, com a antecedência de
  `Grants:NoticeLead` ([060](../operacao/060-configuracao-do-nucleo.md)), a quem concedeu, se essa
  pessoa está ativa e cura o domínio por concessão vigente; senão, e na concessão feita pelo
  comando, à curadoria ativa do domínio, fora a própria pessoa concedida. Sem ninguém a avisar, a
  concessão só é contada no registro do serviço. Ele chega na E5, com período, finalidade e o
  caminho para renovar.
- Acessibilidade: #591. Teste de navegador: #590.
