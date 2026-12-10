# 061 — Banco e serviço de linguagem em desenvolvimento

> Operacional. 2026-12-10.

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
dono do banco e do esquema, e o papel `app`, que só conecta e não é dono de nada. O compose publica
a porta só em `127.0.0.1` e exige três senhas no ambiente, sem valor em arquivo algum:
`POSTGRES_PASSWORD` (superusuário), `DATABASE_OWNER_PASSWORD` e `DATABASE_APP_PASSWORD`, fora do
prefixo `CDG_`, que o núcleo lê do ambiente e recusa quando não reconhece.

O servidor só sobe com TLS e, pela rede, recusa conexão em claro: `DATABASE_TLS_DIR` nomeia a pasta
com `server.crt` e `server.key`, que o compose copia para um volume com o dono e o modo que o
PostgreSQL exige. Uma autoridade local e o
certificado do servidor para `localhost` e `127.0.0.1` saem do comando do README, que apaga a chave
da autoridade.

O servidor registra em `csvlog`, no volume `database-log` (`/var/log/postgresql`, fora do volume
de dados), o que o papel `app` lê e escreve, sem parâmetro de comando nem detalhe de erro. A
partida do núcleo recusa um servidor que registre de outro modo.

O pgaudit, o TLS e os papéis só entram quando o volume nasce vazio. Um volume criado por imagem
anterior fica como estava, e se recria com `docker compose -f tools/database/compose.yml down -v`,
que apaga os dados; o compose exige as quatro variáveis do `up` também aqui, com qualquer valor.

Sem `--wait`, o `up -d` volta antes de o servidor aceitar conexão: na primeira subida, ele cria os
papéis num servidor só local e reinicia, e o `migrate` falha. Com `--wait`, o comando do README
espera a verificação de saúde da imagem responder pela rede e desiste quando ela esgota.

O esquema é aplicado pelo modo `migrate` do mesmo executável, com a credencial de dono, descrito em
[016](016-migracao-do-esquema.md); a partida normal só confere a versão.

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
