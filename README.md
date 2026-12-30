# Conversational Dataset Generator

**English** · [Português](README_PT-BR.md)

[![Verifica código](https://github.com/vitorparras/Conversational-Dataset-Generator/actions/workflows/verify-code.yml/badge.svg?branch=main)](.github/workflows/verify-code.yml)
[![CodeQL](https://github.com/vitorparras/Conversational-Dataset-Generator/actions/workflows/codeql.yml/badge.svg?branch=main)](.github/workflows/codeql.yml)
[![License: AGPL-3.0-or-later](https://img.shields.io/badge/license-AGPL--3.0--or--later-blue.svg)](LICENSE)

A tool for building **annotated conversational datasets in Brazilian Portuguese** from sensitive
material: ingestion, sanitization, context-preserving pseudonymization, assisted human annotation,
agreement metrics and traceable export. Forensic material is the most demanding case it is built
for, not its only domain.

**Who it is for:** research teams that turn real conversations into a dataset without exposing the
people in them, and the people who run such an installation, annotate and audit it.

## Status

The [roadmap](docs/roadmap/README.md) has ten phases. Phases 1 and 2 are complete: the core in
.NET, the language service in Python, encryption done by the application and an immutable custody
chain. Ingestion, sanitization and pseudonymization (phases 3 to 5) are in the code. Access
control, annotation and agreement (phases 6 to 8) are complete. Export (phase 9) works from the
request to the single pickup of the file, with the approval of a second person, but the phase is
not finished. The limits of the export are below.

What holds on `main` today:
- The core serves only over HTTPS, and its database connection is encrypted with the server
  certificate verified against `Database:RootCertificateFile` or the system trust.
- A password has at least 15 characters and is refused if it is on the list of common passwords.
  A password that an administrator sets for someone else is born expired: it only reaches the
  password change and the sign-out.
- Every response carries a content security policy, and a browser request that writes from
  another origin is refused.
- A pull request runs the fast gate; mutation, reproducible packaging and the heavier checks run
  every night and before a phase closes ([0065](docs/decisoes/0065-portao-rapido-e-regua-noturna.md)).

## Limits

This README states only what the code and `docs/` prove today; anything else is a plan.

- **Export is proved only with synthetic material:** automated tests, the whole path on the screens
  in a browser, and a separate program that reads nothing but the exported file and reached the same
  measures in six of them. Those files also show three fixes at work: an item whose arbitration
  chose a reading with no decision leaves the item list (#1681), and a swapped name (#1683) or a
  removal (#1687) that touches an e-mail address takes the whole address, within the limits
  [006](docs/arquitetura/006-modulo-sanitizacao.md) declares. The last adjustment of #1687, for text
  with two at signs, was seen only on the screens.
- **The machine suggests, a person decides.** Automatic recognition can miss or mistake a name, and
  a suggestion never counts as a person's decision
  ([requirement 010](docs/requisitos/010-sugestao-nao-e-anotacao.md)).
- **The `win-x64` package is not tested.** `.github/workflows/package.yml` publishes it, but
  tests and CI run the core only on Linux.
- **No version has been released.** The documentation in `docs/` is in Portuguese.

## How to run (development)

You need the .NET SDK of `global.json`, `uv`, Docker, `openssl` and bash (Git Bash on Windows).
From the repository root, throwaway files: a local certificate authority, the database server's
certificate, valid for `database` and `localhost`, the core's own certificate and its keys:

```
PY="$(uv run --frozen --project language-service python -c 'import sys; print(sys.executable)')"
TLSDB="$(mktemp -d)"; ( cd "$TLSDB" && export MSYS_NO_PATHCONV=1 \
  && openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 30 \
    -subj /CN=cdg-autoridade-local -keyout root.key -out root.crt \
  && openssl req -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -subj /CN=database \
    -keyout server.key -out server.csr \
  && echo subjectAltName=DNS:database,DNS:localhost,IP:127.0.0.1 > san.ext \
  && openssl x509 -req -in server.csr -CA root.crt -CAkey root.key -CAcreateserial -days 30 \
    -extfile san.ext -out server.crt && rm root.key root.srl server.csr san.ext ) 2> /dev/null
KEYS="$(mktemp -d)"; ( umask 077; head -c 32 /dev/urandom | base64 > "$KEYS/chave"; : > "$KEYS/rotulos"
  printf '1:%s\n' "$(head -c 32 /dev/urandom | base64)" > "$KEYS/epocas"
  "$PY" -c 'import uuid; print(uuid.uuid4())' > "$KEYS/instalacao" )
( cd "$KEYS" && MSYS_NO_PATHCONV=1 openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes \
  -subj /CN=localhost -days 30 -keyout tls.key -out tls.crt 2> /dev/null )
```

On Windows the `umask` does not close the files to other users, and the core refuses to start;
leave the key files to your user alone, as [024](docs/operacao/024-arquivos-de-custodia-da-chave.md) asks:

```
( cd "$KEYS" && for f in chave rotulos epocas tls.key; do
  MSYS_NO_PATHCONV=1 icacls "$f" /inheritance:r /grant:r "$USERNAME:F" > /dev/null; done )
```

The database, with the three passwords of `tools/database/new_secrets.sh`, 32 characters each, in
files closed to others; the other variables come from `.env.example`, and the shell's win over it:

```
SECRETS="$(mktemp -d)"; sh tools/database/new_secrets.sh "$SECRETS"
DATABASE_TLS_DIR="$TLSDB" CORE_FILES_DIR="$KEYS" SECRETS_DIR="$SECRETS" \
  docker compose --env-file .env.example up -d --wait database
```

The schema, with the owner credential ([016](docs/operacao/016-migracao-do-esquema.md)):

```
CDG_DATABASE__PASSWORD="$(cat "$SECRETS/owner_password")" dotnet run --project core/src/Core.Host -- migrate \
  --Database:Host=127.0.0.1:5432 --Database:Name=cdg --Database:Username=owner \
  --Database:RootCertificateFile="$TLSDB/root.crt"
```

Then the core, in demonstration mode, with the language service, whose environment `uv` builds
from `uv.lock` with the Portuguese spaCy model:

```
SERVERLOG="$(mktemp -d)"; : > "$SERVERLOG/postgresql.csv"
export DOTNET_ENVIRONMENT=Development
CDG_DATABASE__PASSWORD="$(cat "$SECRETS/app_password")" dotnet run --project core/src/Core.Host -- --Host:Urls=https://127.0.0.1:5080 \
  --Installation:Kind=demonstracao --Passwords:WorkFactor=ITERACOES --Passwords:ResetLinkLifetime=01:00:00 \
  --Passwords:ResetLinkAddress=https://127.0.0.1:5080 --Session:IdleTimeout=00:30:00 --Session:AbsoluteTimeout=08:00:00 \
  --Grants:MaximumDays=90 --Grants:NoticeLead=7 --Annotation:DraftLifetime=7.00:00:00 --Ingestion:Conditions=restrita,intermediaria,permissiva --Ingestion:ReviewSampleSize=5 \
  --Metrics:SmallSliceLimits=dominio-a=10,dominio-b=5 --Taxonomy:Folder="$TAXONOMIA" \
  --Custody:VerificationInterval=00:05:00 \
  --Custody:SealSituation=Manual --Custody:InstallationId="$(cat "$KEYS/instalacao")" \
  --MasterKey:File="$KEYS/chave" --MasterKey:LabelsFile="$KEYS/rotulos" --MasterKey:EpochsFile="$KEYS/epocas" \
  --Tls:CertificateFile="$KEYS/tls.crt" --Tls:KeyFile="$KEYS/tls.key" \
  --Database:Host=127.0.0.1:5432 --Database:Name=cdg --Database:Username=app --Database:RootCertificateFile="$TLSDB/root.crt" \
  --Audit:ServerLogDirectory="$SERVERLOG" --Audit:CompareInterval=01:00:00 --LanguageService:Executable="$PY"
```

`ITERACOES` is a placeholder for the password work factor
([0047](docs/decisoes/0047-fator-de-trabalho-das-senhas.md)), and `TAXONOMIA` the absolute folder with
the taxonomy file of each domain ([064](docs/operacao/064-arquivo-da-taxonomia.md)). A real installation writes `real` in
place of `demonstracao` and also declares `--Custody:LastRecoveryTest` and `--Custody:Holder`
([024](docs/operacao/024-arquivos-de-custodia-da-chave.md)). Next come the first person
([028](docs/operacao/028-criar-primeira-pessoa.md)), the screens at `https://127.0.0.1:5080/` and
opening submissions ([057](docs/operacao/057-abrir-o-envio-numa-instalacao-nova.md)). What each key
accepts and refuses: [060](docs/operacao/060-configuracao-do-nucleo.md); the database and the
language service: [061](docs/operacao/061-banco-e-servico-em-desenvolvimento.md); a published
installation: [021](docs/operacao/021-subir-o-nucleo-publicado.md). The whole installation in
containers, with one command: the same [061](docs/operacao/061-banco-e-servico-em-desenvolvimento.md).

## Contributing

`docs/` is the source of truth; issues are the work to get there. Read [CONTRIBUTING.md](CONTRIBUTING.md)
and [AGENTS.md](AGENTS.md); before a push, `python tools/dev/check.py`. Each CI step: [059](docs/operacao/059-verificacao-local-e-ci.md).

## How to cite

GitHub's "Cite this repository" button reads [CITATION.cff](CITATION.cff). Version, release date
and DOI are added with the first release.

## License and privacy

The software is [AGPL-3.0-or-later](LICENSE): anyone may use, study, modify and redistribute it, also
commercially, and whoever modifies it, or offers it as a network service, publishes the changes
under the same license. **The material and the datasets do not come with the software and are not
licensed:** access is granted case by case, by a contract that restricts use to academic or
research purposes.

No real data comes with this repository: examples use synthetic identifiers, and the automatic
checks refuse a pull request with a document number, phone, e-mail other than the project
contact, machine path, token or key. Whoever operates an installation: [PRIVACY.md](PRIVACY.md).
