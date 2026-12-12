# Licenças de terceiros

> Descrição. Gerado por `tools/dev/third_party.py`, que diz como regenerar.

O que o pacote leva de terceiros, tirado dos locks: o executável do núcleo, de
`core/src/Core.Host/packages.lock.json`, e a pasta do serviço de linguagem, de
`language-service/uv.lock`. A licença é a que cada pacote declara: no nuspec, para o NuGet,
e nos metadados instalados, para o Python. Os alvos do serviço seguem os marcadores
de plataforma do lock. O runtime do .NET, que o executável embute, e o interpretador
Python, que a pasta do serviço leva, não estão em lock: vêm na última tabela, com a
licença que cada projeto declara.

## Núcleo (NuGet)

| Pacote | Versão | Licença declarada |
|---|---|---|
| Microsoft.AspNetCore.App.Internal.Assets | 10.0.16 | MIT |
| Microsoft.Extensions.AmbientMetadata.Application | 11.0.1 | MIT |
| Microsoft.Extensions.Compliance.Abstractions | 11.0.1 | MIT |
| Microsoft.Extensions.Compliance.Redaction | 11.0.1 | MIT |
| Microsoft.Extensions.Configuration | 11.0.1 | MIT |
| Microsoft.Extensions.Configuration.Abstractions | 11.0.1 | MIT |
| Microsoft.Extensions.Configuration.Binder | 11.0.1 | MIT |
| Microsoft.Extensions.DependencyInjection | 11.0.1 | MIT |
| Microsoft.Extensions.DependencyInjection.Abstractions | 11.0.1 | MIT |
| Microsoft.Extensions.DependencyInjection.AutoActivation | 11.0.1 | MIT |
| Microsoft.Extensions.Logging | 11.0.1 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 11.0.1 | MIT |
| Microsoft.Extensions.Logging.Configuration | 11.0.1 | MIT |
| Microsoft.Extensions.Logging.Console | 11.0.1 | MIT |
| Microsoft.Extensions.Options | 11.0.1 | MIT |
| Microsoft.Extensions.Options.ConfigurationExtensions | 11.0.1 | MIT |
| Microsoft.Extensions.Primitives | 11.0.1 | MIT |
| Microsoft.Extensions.Telemetry | 11.0.1 | MIT |
| Microsoft.Extensions.Telemetry.Abstractions | 11.0.1 | MIT |
| Npgsql | 11.0.0 | PostgreSQL |
| System.Diagnostics.DiagnosticSource | 11.0.1 | MIT |
| System.IO.Pipelines | 11.0.1 | MIT |
| System.Text.Encodings.Web | 11.0.1 | MIT |
| System.Text.Json | 11.0.1 | MIT |

## Serviço de linguagem (uv)

| Pacote | Versão | Licença declarada | Alvos |
|---|---|---|---|
| annotated-doc | 0.0.5 | MIT | todos |
| annotated-types | 0.8.0 | MIT | todos |
| anyio | 4.15.1 | MIT | todos |
| blis | 1.3.4 | BSD | todos |
| catalogue | 2.0.10 | MIT | todos |
| certifi | 2026.10.23 | MPL-2.0 | todos |
| charset-normalizer | 3.5.2 | MIT | todos |
| click | 8.5.0 | BSD-3-Clause | todos |
| cloudpathlib | 0.26.0 | MIT License | todos |
| colorama | 0.4.6 | BSD License | win-x64 |
| confection | 0.1.5 | MIT | todos |
| cymem | 2.0.16 | MIT | todos |
| fastapi | 0.151.0 | MIT | todos |
| h11 | 0.16.0 | MIT | todos |
| idna | 3.20 | BSD-3-Clause | todos |
| jinja2 | 3.1.6 | BSD License | todos |
| langcodes | 3.5.1 | MIT License | todos |
| markdown-it-py | 4.2.0 | MIT License | todos |
| markupsafe | 3.0.4 | BSD-3-Clause | todos |
| mdurl | 0.1.2 | MIT License | todos |
| murmurhash | 1.0.16 | MIT | todos |
| numpy | 2.5.4 | BSD-3-Clause AND 0BSD AND MIT AND Zlib AND CC0-1.0 | todos |
| opentelemetry-api | 1.45.2 | Apache-2.0 | todos |
| packaging | 26.3 | Apache-2.0 OR BSD-2-Clause | todos |
| preshed | 3.0.15 | MIT | todos |
| pt-core-news-md | 3.8.0 | CC BY-SA 4.0 | todos |
| pydantic | 2.14.1 | MIT | todos |
| pydantic-core | 2.50.1 | MIT | todos |
| pygments | 2.21.0 | BSD-2-Clause | todos |
| requests | 2.34.2 | Apache-2.0 | todos |
| rich | 15.0.0 | MIT | todos |
| setuptools | 84.2.1 | MIT | todos |
| shellingham | 1.5.4 | ISC License | todos |
| smart-open | 7.7.1 | MIT License | todos |
| spacy | 3.8.7 | MIT | todos |
| spacy-legacy | 3.0.12 | MIT | todos |
| spacy-loggers | 1.0.5 | MIT | todos |
| srsly | 2.5.5 | MIT | todos |
| starlette | 1.8.0 | BSD-3-Clause | todos |
| thinc | 8.3.11 | MIT | todos |
| tqdm | 4.70.1 | MPL-2.0 AND MIT | todos |
| typer | 0.27.3 | MIT | todos |
| typer-slim | 0.24.0 | MIT | todos |
| typing-extensions | 4.16.0 | PSF-2.0 | todos |
| typing-inspection | 0.4.4 | MIT | todos |
| urllib3 | 2.8.0 | MIT | todos |
| uvicorn | 0.54.0 | BSD-3-Clause | todos |
| wasabi | 1.1.3 | MIT | todos |
| weasel | 0.4.3 | MIT | todos |
| wrapt | 2.5.1 | BSD-2-Clause | todos |

## Embutidos fora dos locks

| Pacote | Versão | Licença declarada |
|---|---|---|
| Runtime do .NET (Microsoft.NETCore.App e Microsoft.AspNetCore.App) | o do SDK 10.0.405 | MIT |
| CPython, na distribuição python-build-standalone | 3.12.13 | PSF-2.0 |
