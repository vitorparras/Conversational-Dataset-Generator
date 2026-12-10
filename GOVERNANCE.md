# Governança

Quem decide o quê neste projeto, como alguém passa a revisar, de quem é o código e o que garante
que o projeto continue. Os papéis são três: o dono do repositório, quem revisa uma área e quem
contribui.

## Quem decide

**O dono do repositório aprova e faz o merge de toda mudança**, inclusive as próprias, sempre por
pull request com a verificação verde ([CONTRIBUTING.md](CONTRIBUTING.md)). O arquivo
[`.github/CODEOWNERS`](.github/CODEOWNERS) e a proteção da branch principal impõem isso.

O que o sistema garante e por quê não se decide em pull request: vive em
[`docs/`](docs/README.md), com a hierarquia que lá está. Mudar uma decisão é escrever outra que a
substitua ([README das decisões](docs/decisoes/README.md)). Quem discorda abre issue apontando a
decisão e a condição de revisão dela que se realizou.

## Como alguém passa a revisar

Quem teve pull requests aceitos numa área e já revisou outros nela, com achados que se sustentaram,
pode ser convidado pelo dono. O convite entra por pull request que acrescenta a pessoa ao
`CODEOWNERS` daquela área, e sai do mesmo jeito, a pedido ou por inatividade. Quem revisa uma área
é chamado a cada pull request nela; a aprovação final e o merge continuam do dono.

## De quem é o código

O código é do projeto e é AGPL-3.0, pela [decisão 0009](docs/decisoes/0009-licenca-do-software-e-dos-dados.md).
Toda contribuição entra sob a mesma licença; não há termo de cessão de direitos. O material e os
datasets não são do repositório nem se licenciam por ele: o acesso é por contrato, na mesma decisão.

## Continuidade

O projeto não depende da memória de ninguém: o que foi decidido, e por quê, está em `docs/`, e
cada procedimento está em [`docs/operacao/`](docs/operacao/README.md). O dono pode indicar quem o
substitui por pull request neste arquivo. Sem indicação, a licença garante o resto: qualquer pessoa
pode continuar o trabalho num fork, publicando o que mudar.
