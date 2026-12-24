# 029 — Avaliar qualidade não exige alcançar o texto

> Norma vigente. 2026-10-07.

**É possível consultar métricas, contagens e o estado de uma campanha sem receber nenhum texto do
acervo.**

## Por que existe

Quem avalia o trabalho — quem orienta, quem audita, quem decide se um dataset está pronto — precisa
de números, não de conteúdo.

Sem uma forma de entregar só os números, a única maneira de mostrar o andamento é conceder uma
função que dá acesso ao texto. A avaliação passa a custar uma exposição que ela não precisava, e a
concessão fica mais larga do que a necessidade.

É o oposto do princípio de conceder o mínimo: aqui, a ausência de um caminho estreito obriga a abrir
um largo.

## Critérios de aceitação

**CA-1** — *Dado* alguém com a função de avaliação, *quando* consultar o andamento de uma campanha,
*então* recebe contagens, métricas e distribuições, e nenhum trecho de material.

**CA-2** — *Dado* a mesma pessoa, *quando* tentar alcançar qualquer texto do acervo por qualquer
caminho do sistema, *então* é recusada — a função não dá acesso a conteúdo por via alguma.

**CA-3** — *Dado* um número que identifique poucos itens, *quando* a contagem for pequena o bastante
para que o número aponte um item específico, *então* a resposta informa que o recorte é pequeno
demais, em vez de devolver a contagem.

**CA-4** — *Dado* qualquer consulta de métrica, *quando* ela ocorrer, *então* fica registrada como
acesso, com quem, quando e a que recorte.

## O que não exige

Não exige que a pessoa seja só da avaliação. Cada pessoa tem uma função por domínio, e a medição e o
Andamento de um domínio são de quem tem a Avaliação nele, a função que a
[política de acesso](../privacidade/006-acesso.md) descreve. Ter outra função em outro domínio não
dá nem tira esse acesso.

Não exige que só a Avaliação veja contagem. A de itens decididos, na tela da campanha, é da
Curadoria, a quem as [telas de campanha](../arquitetura/019-telas-campanha-avaliacao-e-parecer.md)
dão essa tela. O parecer, que ela também lê, segue a
[0092](../decisoes/0092-parecer-para-duas-funcoes.md).

Não exige que toda métrica esteja disponível a essa função. A política de acesso define quais, e o
critério é se o número, sozinho, revela conteúdo.
