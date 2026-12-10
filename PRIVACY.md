# Privacidade para quem opera

Este arquivo é para quem instala e opera a ferramenta. As regras que a ferramenta impõe estão em
[`docs/privacidade/`](docs/privacidade/); aqui fica o que elas não fazem por você.

## A ferramenta não torna a instalação conforme

Ela oferece mecanismos: os três destinos de cada trecho ([001](docs/privacidade/001-dado-pessoal.md)),
a cadeia de custódia ([004](docs/privacidade/004-cadeia-de-custodia.md)), o acesso por domínio e
função ([006](docs/privacidade/006-acesso.md)), a reversão autorizada e registrada
([007](docs/privacidade/007-reversao-da-pseudonimizacao.md)). Um mecanismo não decide por que o
dado é tratado, por quanto tempo, nem quem responde por ele. Instalar e configurar bem não basta.

## Quem opera é o controlador

A instituição que mantém a instalação é a controladora do tratamento do dado pessoal que entra
nela: do material e do cadastro de quem a opera
([009](docs/privacidade/009-endereco-de-email-de-quem-opera.md)). Cabe a ela, e não ao projeto:

- a finalidade e a base que autorizam tratar cada material;
- o prazo de guarda e o descarte;
- o atendimento a quem tem dado no material;
- o contrato com quem recebe um dataset ([008](docs/privacidade/008-distribuicao.md));
- a quem comunicar um incidente, e em que prazo; o procedimento de contenção está em
  [008](docs/operacao/008-incidente-vazamento.md).

## O projeto não opera a sua instalação

Não há instância pública ([SECURITY.md](SECURITY.md)), e o material não acompanha o software
([decisão 0009](docs/decisoes/0009-licenca-do-software-e-dos-dados.md)).

## Defeito que expõe dado

Falha da ferramenta que exponha dado pessoal é vulnerabilidade: relate pelo
[SECURITY.md](SECURITY.md), nunca em issue.
