# 0070 — O tamanho do pull request deixa de ser medido

> Decisão vigente. 2026-12-10. Substitui a [0066](0066-limites-viram-relatorio.md) no item 3, o
> teto do pull request, e no pr_size que reprova sem base ou com o diff ilegível. Substituída pela
> [0074](0074-verificacao-em-tools-ci.md) na pasta do executor.

## Contexto

A [0066](0066-limites-viram-relatorio.md) fez do teto do pull request um relatório: o passo
pr_size media as linhas do diff contra o "Teto da fatia: N linhas" da issue e o limite de
1.500, sem reprovar, e reprovava só quando faltava a base ou o diff vinha ilegível. Para ler o
teto, o passo dependia do corpo do pull request e do `gh` autenticado. A verificação de código
passa de um executor próprio, `tools/verify-code`, para ferramentas prontas e scripts curtos, e o
pr_size não tem par entre elas.

## Decisão

**O tamanho do pull request deixa de ser medido.** O passo pr_size sai da verificação, sem
relatório no lugar e sem a reprovação por falta de base ou por diff ilegível. Os itens 1 e 2 da
0066, o tamanho de arquivo, de método e de documento, continuam relatados como ela diz.

## Alternativas recusadas

- **Manter o pr_size como relatório:** é a única peça do executor que lê a issue pelo `gh`, e
  mantê-la deixa o executor vivo só por ela.
- **Trocar por uma ferramenta pronta de tamanho de pull request:** seria uma verificação nova, e a
  troca do executor não acrescenta nenhuma.

## Consequências

O pull request não traz mais o número de linhas contra o teto da fatia. **Piora:** a 0066 recusou
apagar a medição porque ela mostrava onde a leitura pesava; agora o tamanho do pull request
depende só da revisão, que lê o diff sem esse número. A linha "Teto da fatia" da issue deixa de
ser lida por máquina.

## O que reabre esta decisão

Pull requests que a revisão devolve por tamanho, sem que nada os tenha apontado antes.

Ver [regras de escrita](../regras-de-escrita.md).
