# 0068 — Referência externa entra quando se confere pela citação

> Decisão vigente. 2026-12-10. Substitui a regra 6 das [regras de escrita](../regras-de-escrita.md),
> repetida no `AGENTS.md`, que proibia citar o que estivesse fora do repositório.

## Contexto

A regra 6 proibia citar documento que quem clona não pudesse consultar. Ela protegia contra a
citação de contexto privado: projeto, prazo ou medição que ninguém de fora confere. Mas deixava sem
lugar duas coisas que só existem fora: a lei que trata do dado pessoal e da cadeia de custódia, e as
obras que definem as métricas de concordância. Sem elas, quem avalia o método não compara o que o
projeto calcula com o que a literatura define, e quem opera não sabe a que dispositivo legal cada
política corresponde.

## Decisão

**A documentação pode citar fonte de fora do repositório quando qualquer pessoa a confere pela
própria citação.** Lei se cita por número e artigo, com link para o texto oficial; norma técnica,
por número e ano, com link para a página do organismo que a publica; obra, por autores, título,
veículo, ano e DOI quando houver.

O que não se confere continua fora: projeto, prazo, medição, conversa ou documento privado. Fonte
pedida que não se pôde conferir fica de fora até que se possa, e não se completa de memória.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Manter a regra e abrir exceção para a bibliografia | Exceção não escrita vira precedente para qualquer citação |
| Liberar toda referência externa | Volta o problema que a regra 6 resolvia: citação que ninguém confere |
| Copiar para o repositório o texto da lei e da norma | A cópia diverge quando a lei muda, e a norma técnica não é de uso livre |

## Consequências

Passam a existir em `docs/pesquisa/` uma bibliografia e um enquadramento legal, e a revisão confere
cada citação externa abrindo a fonte. **Piora:** link externo quebra sem que a verificação perceba,
porque `tools/verify-docs/checks/links.py` só confere link relativo, e a lei muda de redação sem
aviso. Por isso a citação traz número, artigo e ano, que a identificam mesmo sem o link.

## O que reabre

Se a revisão começar a achar citação externa que não se confere — link morto, artigo renumerado,
obra sem identificação —, a regra volta à mesa, a começar por uma checagem automática desses links.
