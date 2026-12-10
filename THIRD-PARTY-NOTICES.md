# Licenças de terceiros

> Descrição. Gerado por `tools/dev/third_party.py`, que diz como regenerar.

O que o pacote leva de terceiros, tirado dos locks: o executável do núcleo, de
`core/src/Core.Host/packages.lock.json`, e a pasta do serviço de linguagem, de
`language-service/uv.lock`. A licença é a que cada pacote declara: no nuspec, para o NuGet,
e nos metadados instalados, para o Python. O runtime do .NET, que o executável
embute, e o interpretador Python, que a pasta do serviço leva, não estão em lock e
ficam fora.

## Núcleo (NuGet)

| Pacote | Versão | Licença declarada |
|---|---|---|
| Microsoft.AspNetCore.App.Internal.Assets | 10.0.15 | MIT |
| Microsoft.Extensions.AmbientMetadata.Application | 11.0.1 | MIT |
| Microsoft.Extensions.Compliance.Abstractions | 11.0.1 | MIT |
| Microsoft.Extensions.Compliance.Redaction | 11.0.1 | MIT |
| Microsoft.Extensions.Configuration | 11.0.0 | MIT |
| Microsoft.Extensions.Configuration.Abstractions | 11.0.0 | MIT |
| Microsoft.Extensions.Configuration.Binder | 11.0.0 | MIT |
| Microsoft.Extensions.DependencyInjection | 11.0.0 | MIT |
| Microsoft.Extensions.DependencyInjection.Abstractions | 11.0.0 | MIT |
| Microsoft.Extensions.DependencyInjection.AutoActivation | 11.0.1 | MIT |
| Microsoft.Extensions.Logging | 11.0.0 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 11.0.0 | MIT |
| Microsoft.Extensions.Logging.Configuration | 11.0.0 | MIT |
| Microsoft.Extensions.Logging.Console | 11.0.0 | MIT |
| Microsoft.Extensions.Options | 11.0.0 | MIT |
| Microsoft.Extensions.Options.ConfigurationExtensions | 11.0.0 | MIT |
| Microsoft.Extensions.Primitives | 11.0.0 | MIT |
| Microsoft.Extensions.Telemetry | 11.0.1 | MIT |
| Microsoft.Extensions.Telemetry.Abstractions | 11.0.1 | MIT |
| Npgsql | 11.0.0 | PostgreSQL |
| System.Diagnostics.DiagnosticSource | 11.0.0 | MIT |
| System.IO.Pipelines | 11.0.0 | MIT |
| System.Text.Encodings.Web | 11.0.0 | MIT |
| System.Text.Json | 11.0.0 | MIT |

## Serviço de linguagem (uv)

| Pacote | Versão | Licença declarada |
|---|---|---|
| annotated-doc | 0.0.5 | MIT |
| annotated-types | 0.8.0 | MIT |
| anyio | 4.15.1 | MIT |
| blis | 1.3.4 | BSD |
| catalogue | 2.0.10 | MIT |
| certifi | 2026.10.23 | MPL-2.0 |
| charset-normalizer | 3.5.2 | MIT |
| click | 8.5.0 | BSD-3-Clause |
| cloudpathlib | 0.26.0 | MIT License |
| colorama | 0.4.6 | BSD License |
| confection | 0.1.5 | MIT |
| cymem | 2.0.16 | MIT |
| fastapi | 0.151.0 | MIT |
| h11 | 0.16.0 | MIT |
| idna | 3.20 | BSD-3-Clause |
| jinja2 | 3.1.6 | BSD License |
| langcodes | 3.5.1 | MIT License |
| markdown-it-py | 4.2.0 | MIT License |
| markupsafe | 3.0.4 | BSD-3-Clause |
| mdurl | 0.1.2 | MIT License |
| murmurhash | 1.0.16 | MIT |
| numpy | 2.5.4 | BSD-3-Clause AND 0BSD AND MIT AND Zlib AND CC0-1.0 |
| opentelemetry-api | 1.45.2 | Apache-2.0 |
| packaging | 26.3 | Apache-2.0 OR BSD-2-Clause |
| preshed | 3.0.15 | MIT |
| pt-core-news-md | 3.8.0 | CC BY-SA 4.0 |
| pydantic | 2.14.1 | MIT |
| pydantic-core | 2.50.1 | MIT |
| pygments | 2.21.0 | BSD-2-Clause |
| requests | 2.34.2 | Apache-2.0 |
| rich | 15.0.0 | MIT |
| setuptools | 84.2.1 | MIT |
| shellingham | 1.5.4 | ISC License |
| smart-open | 7.7.1 | MIT License |
| spacy | 3.8.7 | MIT |
| spacy-legacy | 3.0.12 | MIT |
| spacy-loggers | 1.0.5 | MIT |
| srsly | 2.5.5 | MIT |
| starlette | 1.8.0 | BSD-3-Clause |
| thinc | 8.3.11 | MIT |
| tqdm | 4.70.1 | MPL-2.0 AND MIT |
| typer | 0.27.3 | MIT |
| typer-slim | 0.24.0 | MIT |
| typing-extensions | 4.16.0 | PSF-2.0 |
| typing-inspection | 0.4.4 | MIT |
| urllib3 | 2.8.0 | MIT |
| uvicorn | 0.54.0 | BSD-3-Clause |
| wasabi | 1.1.3 | MIT |
| weasel | 0.4.3 | MIT |
| wrapt | 2.5.1 | BSD-2-Clause |
