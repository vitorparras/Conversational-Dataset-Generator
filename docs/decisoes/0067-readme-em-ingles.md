# 0067 — README em inglês, com uma versão por idioma

> Decisão vigente. 2026-12-10. Substitui a [0039](0039-idioma-do-codigo-e-do-texto.md) quanto ao
> idioma do README da raiz.

## Contexto

A [0039](0039-idioma-do-codigo-e-do-texto.md) põe em português o que uma pessoa lê, e o README da
raiz é o que uma pessoa lê primeiro. Ele é também a primeira página do repositório público, e quem
chega de fora decide por ela se o projeto lhe serve antes de saber se lê português.

## Decisão

**O `README.md` da raiz é em inglês; cada outro idioma tem o seu arquivo, `README_PT-BR.md` para o
português.** As versões dizem o mesmo e se ligam no topo. O resto da 0039 vale como está: `docs/`
segue inteira em português.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| README em português com um resumo em inglês ao lado | Quem chega de fora ainda abre primeiro o que não lê |
| `docs/` também em inglês | Quem decide, anota e opera lê em português; a razão da 0039 segue de pé |

## Consequências

O README passa a ter duas cópias, e uma mudança nele toca as duas no mesmo PR; a revisão confere
que dizem o mesmo. **Piora:** o README em inglês aponta para documentos em português, e quem não
lê português para na primeira página. Por isso o README é curto e o detalhe fica em `docs/`.

## O que reabre

Se o projeto passar a ter quem opere ou anote sem ler português, a 0039 inteira reabre, e com ela o
idioma de `docs/`.
