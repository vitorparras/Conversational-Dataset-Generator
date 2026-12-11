# 0072 — Um módulo por assunto no serviço de linguagem

> Decisão vigente. 2026-12-11. Substitui a [0066](0066-limites-viram-relatorio.md) quanto a uma
> classe pública por arquivo no Python do serviço de linguagem.

## Contexto

A [0066](0066-limites-viram-relatorio.md) manteve reprovando uma classe pública por arquivo, e no
serviço de linguagem o teste `public_types_per_file` a impunha. O serviço chegou a 38 arquivos para
1.180 linhas em `language-service/src`: o contrato da fronteira tinha um arquivo por mensagem, e o
registro um por enumeração. Quem lê um assunto abre uma pasta inteira, e o arquivo diz menos que o
import que o traz.

## Decisão

**No Python do serviço de linguagem, o arquivo é um módulo por assunto, com quantos tipos públicos o
assunto pedir.** O contrato da fronteira, o registro e os reconhecedores juntam os seus tipos no
mesmo módulo. O teste `public_types_per_file`, a sua fixture e os testes dela saem.

Continuam como a 0066 diz: o tamanho de arquivo, de método e o aninhamento relatados, com 250
linhas por arquivo como referência da revisão; o tipo nomeado em vez de tupla em assinatura
pública; as demais guardas do serviço. O núcleo e `tools/` seguem a 0066 sem mudança.

## Alternativas recusadas

- **Manter a regra e juntar só funções e constantes:** o contrato e o registro são tipos, e o
  ganho sumiria.
- **Tipos com `_` na frente para escapar da regra:** os tipos do contrato e do registro são
  importados de fora do módulo, e o nome mentiria.

## Consequências

O serviço cai para 15 arquivos, e cada assunto se lê num arquivo só. **Piora:** um módulo pode
crescer até misturar assuntos sem que nada o barre; o limite de 250 linhas, relatado, e a revisão
são o que resta para ver isso.

## O que reabre esta decisão

Um módulo do serviço que passe de 250 linhas ou que a revisão devolva por juntar dois assuntos.

Ver [regras de escrita](../regras-de-escrita.md).
