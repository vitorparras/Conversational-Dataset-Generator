# 024 — Arquivos de custódia da chave

> Operacional. 2026-10-30.

Os três arquivos que a [decisão 0044](../decisoes/0044-arquivo-de-custodia-da-chave.md) manda o
núcleo ler na partida: `MasterKey:File` (a chave, uma linha com 32 bytes em base64),
`MasterKey:LabelsFile` (os rótulos de derivação, UTF-8 sem BOM, um por linha) e
`MasterKey:EpochsFile` (as épocas da [0049](../decisoes/0049-chave-por-item-e-epoca.md), uma por
linha como `n:base64 de 32 bytes`). A configuração leva os caminhos, nunca a chave. Vem antes de [023](023-iniciar-o-nucleo-publicado.md).

## Onde moram

Fora da pasta do executável: o núcleo recusa o que estiver dentro dela. Fora também do diretório do
banco e do lugar do [backup](005-backup.md), que o núcleo não enxerga: quem leva o banco ou o
backup não pode levar a chave junto. Só o dono do processo tem acesso. No Linux, modo 600 no
arquivo e 700 na pasta. No Windows, só o usuário do processo, SYSTEM e Administradores. Permissão
mais aberta recusa a partida, e a recusa diz o que viu.

## Criar numa demonstração

A demonstração não tem cópia de guarda, então a chave pode ser descartável. Os valores são os do
exemplo de [021](021-subir-o-nucleo-publicado.md), a trocar pelos do seu ambiente. Sem rótulos
usados, o de rótulos nasce vazio, e o das épocas, com a época 1. O `instalacao` é da [030](030-selo-manual.md):

```
( umask 077; mkdir -p /etc/cdg/custodia; cd /etc/cdg/custodia \
  && head -c 32 /dev/urandom | base64 > chave && : > rotulos \
  && printf '1:%s\n' "$(head -c 32 /dev/urandom | base64)" > epocas && cat /proc/sys/kernel/random/uuid > instalacao )
```

No Windows, tire a herança do arquivo e deixe só o usuário (`icacls ARQUIVO /inheritance:r
/grant:r "%USERNAME%:F"`).

## Instalação real

A chave e os rótulos vêm da cópia de guarda ([002](002-guarda-da-chave.md)), nunca de um sorteio
novo: chave nova sem os rótulos antigos deixa o dado antigo ilegível, e o arquivo de rótulos leva o
conjunto completo. As épocas vêm da cópia do custodiante ([026](026-rotacao-da-epoca.md)). Além dos
arquivos, a instalação real declara quando a recuperação foi testada pela última vez e quem detém a
cópia, e sem isso a partida recusa e nomeia o que falta:

```
--Custody:LastRecoveryTest=AAAA-MM-DD --Custody:Holder=QUEM_DETEM
```

O sistema não verifica a declaração (002). A data sai na linha de partida do registro, e o nome é
apagado dele. A demonstração não declara nada disso.

Numa instalação nova ainda não houve ensaio. Declare o dia em que se conferiu que a cópia de guarda
abre e, depois do passo 6 da [057](057-abrir-o-envio-numa-instalacao-nova.md), troque pela data do
ensaio. Quem abre o envio é o ensaio registrado, nunca essa data ([035](035-registro-do-ensaio.md)).

## Na instalação com o compose

Os três arquivos ficam na pasta de `CORE_FILES_DIR`
([061](061-banco-e-servico-em-desenvolvimento.md)), fechados como acima: modo 600 em cada um e 700
na pasta, criados como na demonstração ou trazidos da cópia de guarda. A cada subida, o serviço
`tls` os copia para o volume `core-files` com o dono do usuário `app` do núcleo (1654) e modo 0600
(`TheTlsServiceHandsEveryFileOfTheOperatorWithTheOwnerAndTheModeItsReaderDemands`), e o núcleo os
lê só de leitura em `/custody`. Se a cópia chegar com outra permissão, a partida recusa como na
seção seguinte (`AnyBitOfGroupOrOthersIsRefusedNamingTheModeInOctal`).

Quem instala cuida de três coisas:

- **O volume é uma segunda cópia da chave.** Quem leva os volumes do Docker leva a chave; não
  ponha o volume `core-files` no mesmo lugar do backup do banco.
- **A origem é a pasta, não o volume.** `docker compose down -v` apaga a cópia, e a próxima subida
  a refaz da pasta; o que muda na pasta, como a época nova da [026](026-rotacao-da-epoca.md), só
  chega ao núcleo na subida seguinte.
- **A pasta não entra no repositório nem na imagem.** O exemplo a põe em `dados/`, que o
  `.gitignore` e o `.dockerignore` excluem; noutro lugar, a exclusão é de quem instala.

## Quando a partida recusa

- **`arquivo ... não encontrado`**: o caminho está errado ou o arquivo não foi criado
- **`permissão aberta` ou `permissão concedida`**: feche o acesso como acima
- **`dentro da pasta do artefato`**: mova o arquivo para fora da pasta do executável e de
  `/opt/cdg`, senão atualizar o artefato troca a pasta e leva a chave junto
- **`tamanho inválido`**: a chave decodificada não tem 32 bytes, e a recusa diz quantos tem
- **`não é base64` ou `linhas`**: o arquivo da chave tem de ter uma linha só
- **`linha N`**: o arquivo de rótulos tem um rótulo vazio ou com espaço em volta nessa linha, ou
  o das épocas tem uma linha que não é `n:base64`, ou repete a época
- **`época ... ausente`**: o banco tem linha embrulhada por uma época que o arquivo não tem; veja a
  [026](026-rotacao-da-epoca.md)
