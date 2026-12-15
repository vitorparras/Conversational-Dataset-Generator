# 061 — Banco e serviço de linguagem em desenvolvimento

> Operacional. 2026-12-11.

Os comandos que sobem os dois estão no [README](../../README_PT-BR.md); aqui, o que eles fazem e o
que exigem. As chaves do núcleo estão em [060](060-configuracao-do-nucleo.md).

## Núcleo

O núcleo é uma solução .NET em `core/Core.slnx`. A versão exata do SDK está em `global.json`, e a
única fonte de pacotes, em `core/nuget.config`. A partir da raiz, nesta ordem:

```
dotnet restore --locked-mode core/Core.slnx
dotnet build core/Core.slnx
dotnet test core/Core.slnx
```

## Banco de dados de desenvolvimento

A imagem de `tools/database/Dockerfile` é PostgreSQL 17, fixado por digest, com a extensão pgaudit
pré-carregada. O script de `tools/database/init/01-database.sh` cria o banco `cdg`, o papel `owner`,
dono do banco e do esquema, e o papel `app`, que só conecta e não é dono de nada. O banco é o
serviço `database` do `compose.yml` da raiz, que publica a porta só em `127.0.0.1`. As três
senhas, a do superusuário, a do `owner` e a do `app`, ficam em arquivos de `SECRETS_DIR`, fechados
aos outros, que `tools/database/new_secrets.sh` gera com 32 caracteres cada, sem o `\r` que o
`openssl` do Windows põe no fim da linha e o banco tomaria como parte da senha; o arquivo gravado
antes com ele fica como está, e se refaz apagando-o e recriando os volumes (abaixo). O
`.env.example` nomeia essa pasta, sem senha, e traz as demais variáveis, todas fora do prefixo
`CDG_`, que o núcleo lê do ambiente e recusa quando não reconhece; as do shell valem sobre as dele.

O servidor só sobe com TLS e, pela rede, recusa conexão em claro: `DATABASE_TLS_DIR` nomeia a pasta
com `server.crt`, `server.key` e `root.crt`, a autoridade que os assinou. Antes do banco, o serviço
`tls` copia cada arquivo para um volume com o dono e o modo que o leitor exige, e com eles os de
`CORE_FILES_DIR`: `tls.crt`, `tls.key` e os de custódia de [024](024-arquivos-de-custodia-da-chave.md).
As senhas vão do mesmo modo, em modo 0400, cada uma só ao volume de quem a lê, montado em
`/run/secrets`: o banco recebe as três, o `migrate` só a do dono e o núcleo só a da aplicação, e
os dois a leem do arquivo por `Database:PasswordFile`, sem a pôr no ambiente. Um
secret do compose não serviria: fora do Swarm ele chega com o dono e o modo que tem no host, e o
compose ignora os que o serviço pede, como mostra o
[código do docker/compose](https://github.com/docker/compose/blob/main/pkg/compose/secrets.go).
O comando do README gera os dois conjuntos, com o certificado do servidor para `database`,
`localhost` e `127.0.0.1`, e apaga a chave da autoridade.

O servidor registra em `csvlog`, no volume `database-log` (`/var/log/postgresql`, fora do volume
de dados), o que o papel `app` lê e escreve, sem parâmetro de comando nem detalhe de erro. A
partida do núcleo recusa um servidor que registre de outro modo.

O pgaudit, o TLS e os papéis só entram quando o volume nasce vazio. Um volume criado por imagem
anterior fica como estava, e se recria com `docker compose --env-file .env.example down -v`, que
apaga os dados de todos os volumes do compose.

Sem `--wait`, o `up -d` volta antes de o servidor aceitar conexão: na primeira subida, ele cria os
papéis num servidor só local e reinicia, e o `migrate` falha. Com `--wait`, o comando do README
espera a verificação de saúde da imagem responder pela rede e desiste quando ela esgota.

O esquema é aplicado pelo modo `migrate` do mesmo executável, com a credencial de dono, descrito em
[016](016-migracao-do-esquema.md); a partida normal só confere a versão.

## Tudo com um comando

Da raiz, com o `.env.example` copiado para `.env` e cada valor trocado,
`docker compose up -d --wait` sobe a instalação inteira em contêineres: o banco, a pasta do
serviço de linguagem, o `migrate` com a credencial de dono e o núcleo em
`https://127.0.0.1:5000/`. O serviço `language-service` não escuta em rede: copia a pasta para um
volume e termina, e o núcleo a monta ao lado do executável e inicia o serviço no próprio loopback,
como pedem [0041](../decisoes/0041-distribuicao-do-servico-de-linguagem.md) e
[0043](../decisoes/0043-quem-escuta-na-porta-prova-o-segredo.md). `GRANTS_MAXIMUM_DAYS` e
`GRANTS_NOTICE_LEAD` levam `Grants:MaximumDays` e `Grants:NoticeLead`, obrigatórias ao servir
([060](060-configuracao-do-nucleo.md)); faltando uma no `.env`, o compose recusa subir. O mesmo vale
para `ANNOTATION_DRAFT_LIFETIME`, que leva `Annotation:DraftLifetime`, o prazo do rascunho, e para
`INGESTION_REVIEW_SAMPLE_SIZE`, que leva `Ingestion:ReviewSampleSize`: sem ela, o sorteio da
amostra de um lote é recusado. `CUSTODY_LAST_RECOVERY_TEST` e `CUSTODY_HOLDER` levam
`Custody:LastRecoveryTest` e `Custody:Holder`, que a instalação real declara ([060](060-configuracao-do-nucleo.md)):
como o compose não distingue o tipo e o núcleo recusa valor vazio, ele as exige também na
demonstração.

Nenhum contêiner ganha privilégio novo; todos descartam as capacidades do kernel, rodam com a raiz
do sistema de arquivos só de leitura e com limite de memória, processador e processos. Só o `tls`
roda como root, com `CHOWN` e `DAC_READ_SEARCH`, para ler os arquivos fechados do operador e
entregá-los ao dono certo; ele, o `language-service` e o `migrate` terminam ao fim do trabalho, e
nenhum serviço reinicia sozinho. Cada imagem base é fixada por digest.

O código da primeira pessoa ([028](028-criar-primeira-pessoa.md)) fica dentro do contêiner, em
`/app`, e sai com `docker compose exec core cat /app/primeira-pessoa.codigo`. Duas limitações: a
imagem do núcleo e a do serviço leem a origem do `.git`, e por isso não se constroem a partir de
uma worktree do git, cujo `.git` é um arquivo; e pela rede do Docker toda conexão chega ao núcleo
com a origem do gateway, de modo que o retardo da entrada ([0048](../decisoes/0048-retardo-da-entrada.md))
conta uma origem só. Na CI, o pull request só valida o compose com `docker compose config`; a
subida inteira roda à noite, no job `offline_start`.

## Serviço de linguagem

O serviço é um projeto Python 3.12 em `language-service/`, com dependências fixadas em
`language-service/uv.lock`; o estilo e a tipagem vêm de `ruff.toml` e `pyrightconfig.json` na
raiz. Ele escuta só em `127.0.0.1` e lê o segredo de inicialização da entrada padrão.
O `uv sync` e o `uv run` instalam os grupos padrão de `language-service/pyproject.toml`:
`dev` e `pt-core-news-md`, o modelo de português do spaCy, sem opção a mais.

```
uv sync --locked --directory language-service
uv run --directory language-service pytest
```

A pasta `language-service/` que o núcleo publicado confere dentro da pasta do executável é
montada por `tools/build-service`, como descreve [018](018-pasta-do-servico.md).
