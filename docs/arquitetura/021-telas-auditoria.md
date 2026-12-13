# 021 — Telas de auditoria

> Descrição. 2026-11-04.
> Estado no código: a A8 está em `core/src/Core.Host/Screens/`; a U1 não existe (#631). As rotas
> estão em `core/src/Core.Host/Endpoints/`.

Função de auditoria: consulta de eventos e acessos sem conteúdo (requisitos 021 e 023). As demais
telas da função estão no documento 015, listadas abaixo.

| ID | Tela | Função | Mostra | Faz | Fase | Issue |
|---|---|---|---|---|---|---|
| U1 | Eventos e acessos | Auditoria | Quem, quando, qual item, sob qual finalidade (a vigente no momento), recusas; nenhum conteúdo | Filtra por pessoa, domínio, período | 6 | #631 (regra #117) |

## Telas da função em outros documentos

| ID | Tela | Documento | Issue |
|---|---|---|---|
| A7 | Custódia | [015](015-telas-administracao-tecnica.md) | #605 |
| A8 | Registro do servidor | [015](015-telas-administracao-tecnica.md) | #606 |

## Observações

- A U1 mostra a finalidade vigente no momento do acesso, não a atual: renovar a concessão não
  reescreve o passado.
- A recusa aparece na lista como evento, sem dizer se o item existe (requisito 017).
- Nenhuma tela da auditoria mostra texto de item; só identificadores e contagens.
