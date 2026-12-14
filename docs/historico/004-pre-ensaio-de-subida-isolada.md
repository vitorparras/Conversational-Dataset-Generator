# 004 — Pré-ensaio de subida isolada

> Histórico. 2026-10-30.

Registro de um **pré-ensaio feito por agente**, para achar lacunas no texto antes do ensaio formal
da [#50](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/50) e da
[#264](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/264). **Não é esse
ensaio**: quem ensaiou foi um agente (Claude Code), não uma pessoa, e o reservado a ele segue em
aberto, agora como critério de término da [fase 10](../roadmap/010-isolamento-e-maquina-nova.md). É o que
valeu naquela máquina, naquele dia; não é regra nem previsão.

## Preparo

O artefato foi construído do commit `ab91d09` (main, árvore limpa), em contêiner Linux x64. A
primeira construção falhou ao montar a pasta do serviço direto no disco do Windows, que não
distingue maiúsculas: o arquivo `terminfo` colidiu (`[Errno 17] File exists`). O procedimento
passou a montar a pasta dentro de um contêiner e copiá-la ao destino em fluxo tar, sem passar por
esse disco. Quem constrói num disco que não distingue maiúsculas precisa disso.

## O ambiente

- Contêiner `debian:12-slim`, 2 GB de memória, em rede interna, sem rota nem DNS externos, sem
  volume, porta nem socket. A prova de isolamento passou nos 7 itens: sem rota padrão; DNS externo
  (`example.com`, `deb.debian.org`) sem resposta; TCP a `1.1.1.1:443` e `8.8.8.8:53` sem conexão;
  DNS interno resolvendo o banco (`db`); TCP ao banco em `db:5432`
- Banco PostgreSQL 17 (imagem de `tools/database`) como irmão na mesma rede, com os papéis `owner` e
  `app`. Endereço, porta e credenciais foram dados em ficha de texto, fora do contêiner
- Chave-mestra ausente: espera a decisão D1 da #53
- Pacotes: a base tinha 88. Instalou-se só `libssl3` (3.0.22-1~deb12u2), que a base não traz; já
  estavam `libc6` 2.36-9+deb12u14, `libgcc-s1` e `libstdc++6` 12.2.0-14+deb12u1

## O artefato

| Parte | SHA-256 |
|---|---|
| nucleo/Core.Host | `6c387186f3385c4fcb48c300578e91894dc012d2e956e318430e28772c147b90` |
| nucleo/appsettings.json | `06c8a2065371cec6d32edeb9881b4cb7023aae11c380a87fe88a37744fc4a2ed` |
| servico/SHA256SUMS | `ea7d26b4ce72a4b7ebfbd2471c730a1d7fa8499b31ec0a82c72e67d4cd9b3987` |
| servico/ORIGIN.json | `4b224eefb064e36967c0bd3c303325aa3ac9edc1f148b21ef37c5488b3285f49` |

O `SHA256SUMS` cobre 13319 arquivos da pasta do serviço. Dentro do contêiner, tudo conferiu com
esses valores.

## Rodada 1

Quem ensaiou recebeu só o `README.md`, a pasta `docs/` desse commit e a ficha do banco, e operou só
dentro do contêiner. Resultado: o critério de subida (núcleo e serviço de pé, banco no esquema 3,
conferências `Passed`, uma análise concluída) e o de queda do serviço (503 com `ConnectionRefused` e
nada gravado) passaram. Nenhum passo passou de 15 minutos. Houve oito improvisos:

| # | Improviso | Correção |
|---|---|---|
| 1 | Pasta do serviço posta fora da pasta do executável; a partida recusou | README, 011, 018 e [021](../operacao/021-subir-o-nucleo-publicado.md) dizem "dentro" |
| 2 | Sem cliente HTTP, `ps` nem `python3` na máquina | [022](../operacao/022-conferir-o-nucleo-publicado.md) consulta por bash; [001](../operacao/001-ambiente.md) |
| 3 | Valor de `language` desconhecido | README e 022: qualquer texto; a Fase 1 o ignora |
| 4 | Como manter o núcleo de pé e onde fica o registro | 021: redirecionamento do console |
| 5 | Porta do banco em `Host`? Argumento ou variável? Caixa | README e 021: porta em `Database:Host`, senha em variável, caixa sem efeito |
| 6 | Senha sem terminal | 021: arquivo de modo 600 lido no shell; sem `docker exec -e` |
| 7 | Achar e derrubar o serviço sem `ps` | 022: varredura de `/proc` e o processo no registro |
| 8 | Conferir o banco sem cliente SQL | 022: o 503 e o registro bastam na Fase 1; o banco, de fora |

Escolha sobre as ferramentas do operador (improviso 2): o procedimento usa só o que a máquina tem,
em vez de a 001 listar cliente HTTP, `ps` e cliente SQL como exigência. O artefato não instala nada
no destino, e essas ferramentas servem a quem opera, não ao sistema; listá-las faria delas
dependência dele.

Lacunas sem improviso: o aviso `libgssapi_krb5.so.2` na partida com banco (opcional; 001 e 021); o
cerco da credencial numa demonstração sem cadeia (021 diz o que vale); o 400 sem corpo para
`resumes` que não é GUID (README e 022); `modelVersion` nulo e zero ocorrências, que é o esperado
da Fase 1, cujo reconhecedor é o vazio (EmptyRecognizer) e não carrega o modelo (022). Um achado
de código ficou fora do texto: a recusa `manifesto ausente` não diz onde procurou
(`ServiceFolderCheck.cs:37`, `ServiceFolder.cs:19`); virou a issue
[#447](https://github.com/vitorparras/Conversational-Dataset-Generator/issues/447).

As correções acima mexem só em texto.

## Rodada 2

Ambiente novo: contêiner e banco recriados do zero, o mesmo artefato de `ab91d09` conferido pelos
mesmos sha256, ficha nova com outras senhas, e só o `README.md` e a pasta `docs/` do commit
`e4ae18d` ao alcance. **Isenção declarada pelo operador:** o reset não apagou a memória da rodada
1, e a rodada 2 foi feita pelo mesmo agente, lembrando dela. Ele diz que não abriu o arquivo da
rodada 1 nem usou auxiliar dela, mas não garante que a lembrança não ajudou. Os resultados da
rodada 2 valem menos que os de uma rodada limpa; a rodada 3 será de outro agente.

Resultado: subida e queda do serviço passaram de novo, com quatro improvisos e duas lacunas de
texto, nenhum passo acima de 15 minutos.

| # | Improviso | Correção |
|---|---|---|
| 1 | A função `rota` não enviava `Content-Type`, e a análise respondeu 415 sem corpo | 022 envia o cabeçalho e cita o 415 |
| 2 | O `&` do 021 (hoje 023, que ficou com a partida) supõe um shell que continua vivo; por `docker exec` não se sabia como manter o núcleo | 021 dá a forma com `docker exec -d` e `exec` |
| 3 | O 021 só tinha o arquivo de senha do papel da aplicação, e o `migrate` pede o do dono | 021 grava um arquivo por papel e dá o comando do `migrate` |
| 4 | Sem `ps`, o PID do núcleo para o SIGTERM | 022 ganha a função `pid`, para o núcleo e para o serviço |

As lacunas eram erros do DEVOPS, autor do texto, na rodada 1, e o operador os achou: o laço de
procura do 022 tinha o `tr` sem o `\0`, e o bloco de partida do 021 vinha com as quebras de linha
trocadas por espaços. A causa foi o modo como o DEVOPS escreveu os arquivos (um script que
interpretou as barras invertidas), e o 022 chegou a ter bytes nulos no meio dele. Os dois blocos
foram reescritos,
e cada comando corrigido foi rodado de fora do ambiente do operador, num contêiner descartável
de mesma base: `migrate` (0 e depois 10), partida com `docker exec -d` e com `&` (saída 0 ao
SIGTERM), `rota` com 200, 503 e 400, e `pid` achando o núcleo e o serviço. Nesse teste o `&` por
`docker exec` sem terminal também sobreviveu; o texto passou a dizer que ele depende disso.

## Rodada 3

Ambiente novo de novo, com os docs do commit `34acefb`. O operador foi o Frontend, um agente que
nunca operou o projeto. Ele disse não ter usado nada da memória de projeto do time, só os
documentos permitidos. Subida e queda do serviço passaram, e nenhum passo passou de 15 minutos.
Houve três improvisos e uma lacuna:

| # | Improviso | Correção |
|---|---|---|
| 1 | Sem critério de pronto da partida; ele adivinhou um `sleep 15` | 023 manda esperar a linha `Now listening on`, ou a saída do núcleo, com limite de 60 s |
| 2 | `cat > arquivo # Ctrl-D` supõe terminal, e não há com `docker exec` | 021 dá a forma de fora, `printf` na entrada do `docker exec -i`, sem quebra de linha no fim |
| 3 | Sem como gravar `/tmp/f.sh` a partir de fora | 022 grava as funções por `docker exec -i` com documento aqui, e chama por outro |
| 4 | (lacuna) O código de saída 0 do SIGTERM não se lia com `docker exec -d` | 023: o shell pai grava o código em `/tmp/nucleo.saida` |

Cada comando corrigido foi rodado, extraído literalmente dos documentos, num contêiner descartável:
`migrate` (10, esquema em dia), partida com `-d` pronta em 4 a 5 s, saída 0 ao SIGTERM lida no
arquivo, e senha recusada dando saída 69 em 1 s, com a causa no registro.

## O que se achou sobre os resets

Os `/clear` dessa sessão não funcionavam: o Git Bash convertia o caminho do comando. Por isso a
memória da rodada 1 sobreviveu na rodada 2, o que o operador já declarara, e a rodada 2 vale menos
que uma rodada limpa. A rodada 3 não teve esse problema, porque foi feita por outro agente. Com o
caminho sem conversão, o reset passou a funcionar, e a rodada 4 conta com isso.

## Rodada 4

O operador foi o Backend, com o contexto zerado de verdade, e os docs do commit `6c81d4f`. Subida,
queda do serviço e encerramento com saída 0 passaram, com quatro improvisos e quatro lacunas.

| # | Improviso | Correção |
|---|---|---|
| 1 | `/tmp/...` reescrito pelo Git Bash do Windows em todo `docker exec` (ele sabia por uma nota de memória, não pelo texto) | 021 diz `MSYS_NO_PATHCONV=1` num parágrafo único |
| 2 | Só a partida e as senhas tinham a forma de fora; as aspas aninhadas da espera não se copiavam | Todo bloco passa a ser comando de um shell na máquina, e a forma de fora é uma só: o bloco inteiro em `docker exec -i CONTEINER bash -s` com documento aqui |
| 3 | Sem critério de que o núcleo sumiu depois do SIGTERM | 023: `/tmp/nucleo.saida` deixa de estar vazio, com limite de 30 s |
| 4 | `sleep 2` chutado depois do `kill -9` | 022 consulta o `/status` até aparecer `Unavailable`, com limite de 30 s |

Lacunas: a segunda linha `Error: libgssapi_krb5...`, que assusta, passou a constar do aviso (023);
a senha vinha de um arquivo da ficha e foi digitada, e agora é lida dele com `sed` (021);
as senhas não eram apagadas, e 023 as apaga no fim; e "nada gravado" continua provado só pelo corpo
do 503 e pelo registro, pois o operador não tem cliente SQL.

A decisão de forma foi do Arquiteto: o procedimento é escrito para um shell na máquina, com comandos
simples. Os blocos foram rodados do jeito do operador, do Git Bash, cada um inteiro em `docker exec
-i bash -s`, num banco novo: `migrate` (0), partida (volta em 4 s), espera (1 s), rotas, `kill -9`
com espera pelo `Unavailable`, SIGTERM com saída 0, e senha recusada dando saída 69 em 1 s. Sem
`MSYS_NO_PATHCONV=1`, o `ls /tmp` do contêiner vira um caminho do Windows, como o texto avisa.

## Rodada 5

O operador foi o Backend, sem memória do sistema (tinha só um índice de notas do projeto, que não
ensina a operar), com os docs do commit `58282b2` sem este registro. Subida, queda do serviço,
encerramento com saída 0 e `migrate` com 0 passaram, e nenhum valor foi adivinhado: banco, usuários,
porta e senhas vieram da ficha, e o resto do texto. Houve três improvisos leves:

| # | Improviso | Correção |
|---|---|---|
| 1 | O texto não dizia se o núcleo em segundo plano sobrevive ao fim do `docker exec` nem se a partida e a espera cabem num bloco | 023 diz que ele sobrevive e que a espera pode ir no mesmo bloco ou noutro |
| 2 | Sem comando para ler a linha `interrompida` no registro | 022 acrescenta a leitura, com espera, porque a linha chega um instante depois da resposta |
| 3 | Conferências a mais que o texto não pede (listar pastas, contar bytes das senhas) | Nada a corrigir |

Também ficaram dois ajustes de texto: o 021 diz que `FICHA` e `CONTEINER` são marcadores a trocar,
com exemplos de caminho no Git Bash, e a função `rota` do 022 passou a terminar a saída com uma
quebra de linha, porque o corpo da resposta não a traz e a linha seguinte do terminal vinha colada
nele. Os blocos foram rodados de novo do jeito do operador, inteiros em `docker exec -i bash -s`,
com a partida e a espera no mesmo bloco, o núcleo vivo na chamada seguinte, a linha `interrompida`
lida pelo 022 e o encerramento com saída 0.

## Rodada 6

O operador foi o Backend, de novo sem memória do sistema, com os docs do commit `66b3381` sem este
registro. Subida (CA-1), queda do serviço (CA-2) e encerramento com saída 0 passaram, com o
`migrate` em 0 e **nenhum improviso**: cada comando veio de um bloco do texto, trocando só os
marcadores `FICHA` e `CONTEINER` e pondo `MSYS_NO_PATHCONV=1`. Uma observação, sem improviso: o
`pid` do 023 vem do `/tmp/f.sh` criado no 022, e quem encerrasse sem passar pelo 022 não o teria.

**Ressalva.** "Nada parcial gravado" foi provado só pelo corpo do 503 e pela linha `interrompida` do
registro, sem consulta SQL, porque a máquina do operador não tem cliente SQL. Na Fase 1 também não
há tabela que receba análise, de modo que a consulta não teria o que mostrar.

## Rodada 7: sobre o main da fase 2

Refeita em 2026-11-05 sobre o main `3336a2e8` (o commit completo é
`3336a2e8b3e1449664968df7b0a15fe114736920`), porque desde a rodada 6 mudaram o README e as docs
001, 016, 023 e 024 e entraram a 026 a 031. O artefato `linux-x64` foi construído desse commit, com
o SDK 10.0.403 num contêiner de 3 GB e a pasta do serviço montada num contêiner Linux e levada em
`.tar`, e tudo conferiu de novo dentro da máquina do ensaio:

| Parte | SHA-256 |
|---|---|
| nucleo/Core.Host | `564afdb91d71a6e2f37e570c94caebb9c9aaabf621b1d02a0a9bfcb849588aea` |
| nucleo/appsettings.json | `7c9d0624f1bc636ef8bf852a25105ea00c01e1b6eaf4c90a6d73f93db802e1e6` |
| servico/SHA256SUMS | `a368b4f5fcc6f12321ebcf7fa5aa4dea7dd71b65507253cfb1da10b165ee47e8` |
| servico/ORIGIN.json | `5a81e6516c5899a6f1ac56190574d55381e3b13f15bbbc89478b685b2caea5bc` |
| servico/language-service-linux-x64.tar | `dfe31978347d6a53ddfb8ef24185dbfb7bb5af85f66fa381adfcb12635e7af17` |

O `SHA256SUMS` cobre 13086 arquivos. **Ambiente da rodada 7:** `debian:12-slim` de 2 GB em rede
interna, com a prova de isolamento nos mesmos 7 itens, banco PostgreSQL 17 irmão e ficha só com o
que a 001 põe no ambiente. A base tinha 88 pacotes e ficou com 89: só `libssl3` 3.0.22-1~deb12u2
(os outros três da 001 já estavam). **Ensaiou** o QA, um agente (Claude Code) sem memória do
projeto, lendo só o `README.md` e `docs/` do commit. A subida (com análise 200), a queda do serviço
(503 `ConnectionRefused`, nada gravado, linha `interrompida`) e o SIGTERM com saída 0 passaram, com
cinco improvisos:

| # | Improviso | Correção |
|---|---|---|
| 1 | Sem `openssl` na máquina: o certificado foi gerado fora e o cliente TLS feito com o Python do serviço | 001 lista o pacote `openssl` (cliente TLS e gerador do certificado de 025), e o ambiente passou a instalá-lo |
| 2 | A partida saiu com 78: faltava `--MasterKey:EpochsFile`, que a 024 cita | 023 passa o argumento |
| 3 | `Audit:ServerLogDirectory` apontava para uma pasta que não existia; com root a pasta contava como gravável (69), e sem o grupo, como ilegível (69) | 001 e a nova [032](../operacao/032-conta-do-nucleo.md): a conta é não root e do grupo do registro, com a conferência da pasta; o ambiente monta o `csvlog` do servidor só para leitura e a ficha diz a pasta, o grupo e a conta |
| 4 | `ITERACOES` sem valor sugerido na demonstração | 023 usa 100000 |
| 5 | 401 sem dizer como entrar; o `create-person` sem `--Installation:Kind` saía com 78 | 022 entra com a pessoa de 028 (`entrar`, com cookie); 028 pede o `Kind` e a nova [033](../operacao/033-primeira-pessoa-numa-maquina-operada-de-fora.md) dá a forma sem terminal |

Duas coisas só se viram ao testar. O `create-person` sem `Kind` vale como instalação real, e o fator
100000 fica abaixo do piso de 600000, o que dá o 78. E o núcleo como root passa na conferência do
registro quando a montagem é só de leitura (a recusa por "gravável" só ocorre numa pasta comum), o
que a 032 diz. O 021 passou a mandar rodar os blocos como a conta, com `docker exec -u`.

As docs 032 e 033 existem porque o teto de 60 linhas por documento não deixava a 001, a 023 e a
028 acomodar o texto novo. **Ambiente corrigido:** `openssl` instalado (90 pacotes), volume do
`csvlog` montado em `/var/log/postgresql` só para leitura, conta `nucleo` (não root, grupo
`postgres` de gid 999, dona de `/opt/cdg` e `/etc/cdg`), e a ficha com esses dados. Cada bloco
corrigido foi extraído do texto e rodado, do jeito do operador (inteiro em `docker exec -i -u
nucleo bash -s`, no Git Bash com `MSYS_NO_PATHCONV=1`), num contêiner descartável e num banco novo:
cópia da pasta do serviço, `migrate` (0), custódia, certificado, `create-person` (0), a conferência
da pasta, a partida (pronta), a entrada e as rotas, a queda do serviço (503, linha `interrompida`)
e o SIGTERM (saída 0). Recusas conferidas à mão: sem o grupo, 69 em `ServerLog`.

## Rodada 8

Em 2026-11-05, com os docs de `9ee926c1`, o mesmo artefato de `3336a2e8` (mesmos sha256 da rodada
7, conferidos dentro da máquina) e um QA zerado, de novo um agente (Claude Code). O ambiente era o
corrigido da rodada 7: `debian:12-slim` de 2 GB em rede interna, com a prova de isolamento nos 7
itens e nos 5 do registro e da conta, e 90 pacotes (a base mais `libssl3` e `openssl`). A subida, a
queda do serviço e o encerramento com saída 0 passaram, e nenhum comando falhou de primeira. Houve
três improvisos de texto:

| # | Improviso | Correção |
|---|---|---|
| 1 | Sem índice da ordem dos documentos: ele a deduziu (021, 024, 025, 033, 023, 022) | A 021 abre com a sequência numerada dos documentos |
| 2 | O `sed` da senha do papel da aplicação estava só na prosa, e ele montou o comando | Passou a bloco, ao lado do do dono |
| 3 | A senha da pessoa sem exemplo nem regra à vista | A 033 diz a regra (não vazia, sem aspas nem barra invertida, sem quebra de linha no fim) e dá um exemplo de demonstração |

Sem correção: um `timeout 20` posto por precaução, e o README não aberto na 021, porque a 023 já
trazia os valores. Os dois blocos corrigidos foram extraídos do texto e rodados do jeito do operador
num contêiner e num banco novos: os dois `sed` gravaram os arquivos de modo 600 com a senha certa, o
`migrate` saiu com 0 e o `create-person` com a senha do exemplo, com 0.

## Rodada 9

Em 2026-11-05, com os docs de `f3985842`, o mesmo artefato de `3336a2e8` e um QA zerado (agente,
Claude Code), no ambiente da rodada 8: contêiner `debian:12-slim` de 2 GB em rede interna, 90
pacotes, isolamento nos 12 itens, sem falha. A subida (com análise 200), a queda do serviço (503
`ConnectionRefused`, nada gravado, linha `interrompida`) e o SIGTERM com saída 0 passaram **sem
improviso** e sem comando falho. Uma observação, sem efeito: o `sed` da senha de 021 deixa a quebra
de linha no fim dos arquivos de senha, e o `$(cat ...)` que os lê a descarta, de modo que a senha
chega certa ao núcleo e ao `migrate`. Nada a corrigir.

Depois da revisão do PR #655, cinco menores de texto (032, 021, 022 e 033) foram corrigidos, e cada
bloco alterado rodou como shell dentro da máquina, sem o `docker exec` no texto (o contêiner só
transportou o bloco): o `sed` de dentro (021), a senha da pessoa e a entrada (022), a partida
e a queda.

## Conclusão

A Fase 1 passou sem improviso na rodada 6, e a Fase 2, nas rodadas 7 a 9, sobre o main
`3336a2e8`: a rodada 7 achou cinco improvisos, a 8 achou três, e a 9 passou sem nenhum. O texto de
021 a 025, 028, 032 e 033, com a 001, basta a um agente sem memória do sistema para subir o núcleo
publicado da Fase 2 numa máquina Debian sem rede, com banco irmão: custódia, certificado, migração,
primeira pessoa, entrada, queda do serviço e encerramento com saída 0. **Não é o ensaio da #50 nem
da #264.** Foi um agente, num ambiente montado por quem escreveu o texto, e a rodada 2 teve memória
residual da 1 (o reset que não funcionava). O que vale daqui é o texto corrigido, não uma
aprovação. Os commits citados (`e4ae18d` a `66b3381`) são desta branch; com squash, sobrevivem na
referência do PR #450. Os da Fase 2 (`9ee926c1`, `f3985842`) são do PR de docs da #50.

## O que fica para o ensaio formal, por uma pessoa, na fase 10 (#50 e #264)

O ensaio formal deixou de ser critério de término das fases 1 e 2 e passou a ser da
[fase 10](../roadmap/010-isolamento-e-maquina-nova.md). O que segue não é pendência dessas fases.

- **Uma pessoa**, que nunca viu o projeto, com o tempo dela medido; o pré-ensaio mediu agentes
- **O artefato publicado** pelo fluxo de empacotamento, com os hashes dele, e não o construído
  localmente do commit; e o mesmo para o destino `win-x64`, que não foi tocado
- **Uma máquina**, e não um contêiner de rede interna: usuário do serviço, permissões da pasta,
  como o núcleo é mantido de pé e reiniciado, e o isolamento de rede do ambiente de verdade
- **O registro do servidor e a conta de verdade**: o pré-ensaio montou o `csvlog` num volume só de
  leitura e deu ao ensaiador a conta `nucleo`, não root e do grupo do registro; numa máquina, é
  quem opera que cria a conta, o grupo e a permissão da pasta ([032](../operacao/032-conta-do-nucleo.md))
- **Instalação real**, com a chave-mestra (decisão D1 da #53, que ficou de fora; a demonstração usou
  chave, rótulos e épocas descartáveis) e o cerco da credencial de
  [010](../operacao/010-credencial-de-dono-do-banco.md): a verificação da cadeia antes e depois do
  `migrate` e o registro da janela, que a demonstração dispensou, e um certificado de verdade no
  lugar do autoassinado de [025](../operacao/025-certificado-do-canal-cifrado.md)
- **A entrada e a primeira pessoa com a senha de quem a usa**: o pré-ensaio deu a senha de
  demonstração do texto, e a senha guardada onde a instalação guarda segredos
  ([028](../operacao/028-criar-primeira-pessoa.md)) não foi exercida
- **Guarda da chave, backup e restauração** ([002](../operacao/002-guarda-da-chave.md),
  [005](../operacao/005-backup.md), [006](../operacao/006-restauracao.md)), fora do pré-ensaio
- **Conferência no banco** por quem opera o banco, com cliente SQL, de que a análise recusada não
  deixou nada; só faz sentido quando houver tabela que receba análise
- **Reconhecedor com modelo**: o da Fase 1 é o vazio, e `modelVersion` nulo e zero ocorrências não
  provam o serviço de linguagem em uso real
- **A mensagem de `LanguageServiceFolder`**, que não diz onde procurou (`ServiceFolderCheck.cs:37`),
  fica para a issue #447 e para o texto do ensaio, que hoje avisa disso
- **O registro do ensaio formal** é o 001 de histórico, reservado a ele; este documento não o
  substitui
