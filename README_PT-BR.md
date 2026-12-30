# Conversational Dataset Generator

[English](README.md) · **Português**

[![Verifica código](https://github.com/vitorparras/Conversational-Dataset-Generator/actions/workflows/verify-code.yml/badge.svg?branch=main)](.github/workflows/verify-code.yml)
[![CodeQL](https://github.com/vitorparras/Conversational-Dataset-Generator/actions/workflows/codeql.yml/badge.svg?branch=main)](.github/workflows/codeql.yml)
[![Licença: AGPL-3.0-or-later](https://img.shields.io/badge/licen%C3%A7a-AGPL--3.0--or--later-blue.svg)](LICENSE)

Ferramenta para construir **bases conversacionais anotadas em português brasileiro** a partir de
material sensível: ingestão, sanitização, pseudonimização que preserva contexto, anotação humana
assistida, métricas de concordância e exportação rastreável. O material forense é o caso mais
exigente para o qual ela foi feita, não o seu único domínio.

**Para quem:** equipes de pesquisa que transformam conversas reais em dataset sem expor as pessoas
que estão nelas, e quem opera essa instalação, anota e audita.

## Estado

O [roadmap](docs/roadmap/README.md) tem dez fases. As fases 1 e 2 estão concluídas: o núcleo em
.NET, o serviço de linguagem em Python, a cifra feita pela aplicação e a cadeia de custódia
imutável. Ingestão, sanitização e pseudonimização (fases 3 a 5) estão no código. O controle de
acesso, a anotação e a concordância (fases 6 a 8) estão concluídos. A exportação (fase 9) funciona
do pedido à retirada única do arquivo, com a aprovação de uma segunda pessoa, mas a fase não está
concluída. Os limites da exportação estão abaixo.

O que vale no `main` hoje:
- O núcleo só serve por HTTPS, e a conexão dele com o banco é cifrada, com o certificado do
  servidor verificado contra o `Database:RootCertificateFile` ou a confiança do sistema.
- A senha tem ao menos 15 caracteres e é recusada se estiver na lista de senhas comuns. A senha
  que quem administra põe para outra pessoa nasce vencida: só alcança a troca da senha e a saída.
- Toda resposta leva uma política de conteúdo, e o pedido do navegador que escreve a partir de
  outra origem é recusado.
- O pull request roda o portão rápido; a mutação, o empacotamento reproduzível e as verificações
  mais pesadas rodam toda noite e antes de fechar uma fase ([0065](docs/decisoes/0065-portao-rapido-e-regua-noturna.md)).

## Limites

Este README diz só o que o código e `docs/` provam hoje; o resto é plano.

- **A exportação só está provada com material sintético:** testes automáticos, o caminho inteiro
  pelas telas, no navegador, e um programa separado que não lê nada além do arquivo exportado e
  chegou às mesmas medidas em seis deles. Esses arquivos mostram também três consertos: o item em que
  a arbitragem escolheu uma leitura sem decisão sai da lista de itens (#1681), e o nome trocado
  (#1683) ou a remoção (#1687) que toca um endereço eletrônico leva o endereço inteiro, com os
  limites que a [006](docs/arquitetura/006-modulo-sanitizacao.md) declara. O último ajuste da #1687,
  para texto com duas arrobas, só foi visto nas telas.
- **A máquina sugere, a pessoa decide.** O reconhecimento automático pode deixar passar ou errar um
  nome, e a sugestão nunca conta como decisão de pessoa
  ([requisito 010](docs/requisitos/010-sugestao-nao-e-anotacao.md)).
- **O pacote `win-x64` não é testado.** O `.github/workflows/package.yml` o publica, mas os
  testes e a CI rodam o núcleo só em Linux.
- **Nenhuma versão foi publicada.** A documentação em `docs/` é em português.

## Como rodar (desenvolvimento)

Precisa do SDK .NET de `global.json`, `uv`, Docker, `openssl` e bash (Git Bash no Windows). Da raiz
do repositório, os arquivos descartáveis: uma autoridade certificadora local, o certificado do
servidor do banco, válido para `database` e `localhost`, o certificado do núcleo e as chaves:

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

No Windows o `umask` não fecha os arquivos aos outros usuários, e a partida do núcleo recusa;
deixe os arquivos de chave só ao seu usuário, como pede a [024](docs/operacao/024-arquivos-de-custodia-da-chave.md):

```
( cd "$KEYS" && for f in chave rotulos epocas tls.key; do
  MSYS_NO_PATHCONV=1 icacls "$f" /inheritance:r /grant:r "$USERNAME:F" > /dev/null; done )
```

O banco, com as três senhas de `tools/database/new_secrets.sh`, de 32 caracteres cada, em arquivos
fechados aos outros; as outras variáveis vêm do `.env.example`, e as do shell valem sobre ele:

```
SECRETS="$(mktemp -d)"; sh tools/database/new_secrets.sh "$SECRETS"
DATABASE_TLS_DIR="$TLSDB" CORE_FILES_DIR="$KEYS" SECRETS_DIR="$SECRETS" \
  docker compose --env-file .env.example up -d --wait database
```

O esquema, com a credencial de dono ([016](docs/operacao/016-migracao-do-esquema.md)):

```
CDG_DATABASE__PASSWORD="$(cat "$SECRETS/owner_password")" dotnet run --project core/src/Core.Host -- migrate \
  --Database:Host=127.0.0.1:5432 --Database:Name=cdg --Database:Username=owner \
  --Database:RootCertificateFile="$TLSDB/root.crt"
```

Depois o núcleo, em demonstração, com o serviço de linguagem, cujo ambiente o `uv` monta a partir
de `uv.lock` com o modelo de português do spaCy:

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

`ITERACOES` é marcador do fator de trabalho das senhas
([0047](docs/decisoes/0047-fator-de-trabalho-das-senhas.md)), e `TAXONOMIA`, da pasta absoluta com o
arquivo da taxonomia de cada domínio ([064](docs/operacao/064-arquivo-da-taxonomia.md)). A instalação real escreve `real` no
lugar de `demonstracao` e declara também `--Custody:LastRecoveryTest` e `--Custody:Holder`
([024](docs/operacao/024-arquivos-de-custodia-da-chave.md)). Em seguida vêm a primeira pessoa
([028](docs/operacao/028-criar-primeira-pessoa.md)), as telas em `https://127.0.0.1:5080/` e a
abertura do envio ([057](docs/operacao/057-abrir-o-envio-numa-instalacao-nova.md)). O que cada chave
aceita e recusa: [060](docs/operacao/060-configuracao-do-nucleo.md); o banco e o serviço de
linguagem: [061](docs/operacao/061-banco-e-servico-em-desenvolvimento.md); uma instalação
publicada: [021](docs/operacao/021-subir-o-nucleo-publicado.md). A instalação inteira em
contêineres, com um comando: a mesma [061](docs/operacao/061-banco-e-servico-em-desenvolvimento.md).

## Como contribuir

`docs/` é a fonte da verdade; as issues são o trabalho para chegar lá. Leia o [CONTRIBUTING.md](CONTRIBUTING.md)
e o [AGENTS.md](AGENTS.md); antes do push, `python tools/dev/check.py`. Cada passo da CI: [059](docs/operacao/059-verificacao-local-e-ci.md).

## Como citar

O botão "Cite this repository" do GitHub lê o [CITATION.cff](CITATION.cff). Versão, data e DOI
entram com a primeira versão publicada.

## Licença e privacidade

O software é [AGPL-3.0-or-later](LICENSE): qualquer um pode usar, estudar, modificar e redistribuir,
inclusive comercialmente, e quem modificar, ou oferecer o sistema como serviço pela rede, publica
as alterações sob a mesma licença. **O material e os datasets não acompanham o software e não se
licenciam:** o acesso é concedido caso a caso, por contrato que restringe o uso a finalidade
acadêmica ou de pesquisa.

Nenhum dado real acompanha este repositório: os exemplos usam identificadores sintéticos, e a
verificação automática reprova o pull request com número de documento, telefone, e-mail que não
seja o contato do projeto, caminho de máquina, token ou chave. Para quem opera uma instalação:
[PRIVACY.md](PRIVACY.md).
