# 021 — Telas de auditoria

> Descrição. 2026-11-04.
> Estado no código: a A8 e a U1 estão em `core/src/Core.Host/Screens/`, e as rotas, em
> `core/src/Core.Host/Endpoints/`. A série da U1 está em `core/src/Core.Persistence/Custody/`.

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
- A U1 mostra a pessoa pelo nome de uso a quem audita. A consulta de quem é um código da campanha
  aparece com quem consultou, quando e em que campanha; a tela não diz de quem era o código, que
  fica só na referência do evento.
- Da exportação, a U1 mostra cada ato da cadeia: pedir ou mandar produzir, aprovar, recusar,
  produzir, parar na conferência, liberar um achado, retirar e abrir quem recebe. A linha diz quem
  agiu e o número do pedido. Quem recebe não está na cadeia e não aparece; as telas da exportação
  são da curadoria.
- O domínio de cada linha vem de `public.event_domain`, que lê só o domínio do item, nunca o
  material. A recusa de rota e a leitura do mapa de reversão não têm domínio na cadeia: aparecem
  com "–" e saem do filtro por domínio.
- O filtro por domínio lista uma vez os itens do domínio, com `public.domain_event_items`, antes
  de cortar a página. `public.event_domain` só roda para as linhas mostradas.
- Os tipos de item com domínio vêm de uma lista só, `public.event_item_sources`, que as duas
  funções leem: um tipo novo entra nela e chega às duas.
- As duas funções só atendem a credencial da aplicação, além do dono. A auditoria precisa do
  domínio do item sem ter acesso ao conteúdo. As funções respondem só o número do domínio ou o
  tipo e o identificador do item, e essa credencial é a que a tela usa.
- Com uma pessoa e só as recusas, a U1 é a série de recusas dessa pessoa, inclusive as de reversão.
