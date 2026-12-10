# Governança

Quem decide o quê neste projeto, como alguém passa a revisar, de quem é o código e o que garante
que o projeto continue. Os papéis são três: o dono do repositório, quem revisa uma área e quem
contribui.

## Quem decide

O dono do repositório aprova e faz o merge, pelo caminho que o [CONTRIBUTING.md](CONTRIBUTING.md)
descreve, inclusive o de quem discorda de uma decisão. O [`.github/CODEOWNERS`](.github/CODEOWNERS)
pede a revisão dele em todo o repositório.

O que o sistema garante e por quê não se decide em pull request: vive em
[`docs/`](docs/README.md), com a hierarquia que lá está, e mudar uma decisão é escrever outra que a
substitua ([README das decisões](docs/decisoes/README.md)).

## Como alguém passa a revisar

Quem teve pull requests aceitos numa área e já revisou outros nela, com achados que se sustentaram,
pode ser convidado pelo dono. O convite entra por pull request que acrescenta a pessoa ao
`CODEOWNERS` daquela área, ao lado do dono, e sai do mesmo jeito, a pedido ou por inatividade.
Quem revisa é chamado a cada pull request da área; por combinado, a aprovação dessa pessoa não
substitui a do dono, que continua sendo quem faz o merge.

## De quem é o código

O código é do projeto e é AGPL-3.0-or-later, pelas decisões [0009](docs/decisoes/0009-licenca-do-software-e-dos-dados.md) e [0069](docs/decisoes/0069-agpl-ou-versao-posterior.md);
a licença das contribuições está no [CONTRIBUTING.md](CONTRIBUTING.md), e não há termo de cessão
de direitos. O material e os datasets não são do repositório: o acesso é por contrato, na mesma
decisão.

## Continuidade

O projeto não depende da memória de ninguém: o que foi decidido, e por quê, está em `docs/`, e
cada procedimento está em [`docs/operacao/`](docs/operacao/README.md). O dono pode indicar quem o
substitui por pull request neste arquivo. Sem indicação, a licença garante o resto: qualquer pessoa
pode continuar o trabalho num fork, publicando o que mudar.
