# 0065 — Portão rápido no pull request e régua pesada à noite

> Decisão vigente. 2026-12-09. Substitui a [0059](0059-mutacao-do-diff-e-noturna.md) quanto à
> mutação no pull request e a [0007](0007-garantia-de-qualidade.md) quanto ao bloqueio pela mutação.
> Substituída pela [0073](0073-prova-da-regua-deixa-de-rodar.md) quanto à prova da régua, pela
> [0095](0095-argumento-fora-da-regua-e-partes-pelo-tempo.md) quanto ao que a mutação deixa de
> rodar e pela [0097](0097-core-host-com-banco-em-perna-propria.md) e pela
> [0124](0124-server-guarantees-com-banco-em-perna-propria.md) quanto às pernas dos testes com
> banco.

## Contexto

Um pull request rodava, além do build e dos testes, a mutação dos módulos alcançados, a construção
reproduzível, a partida sem rota de rede, a pasta do serviço reproduzível e a prova de que a régua
reprova. Esses jobs rodavam em paralelo e não alongavam a espera, de cerca de 20 minutos: ela vem
da cadeia build, testes do núcleo e núcleo .NET, que roda depois dos testes. Eles ocupavam
máquinas, e a mutação reprovava o pull request por um defeito que a noturna também pega. Uma
dependência com vulnerabilidade recém-publicada reprovava um pull request que não tocava nela.
Encurtar a espera exige mexer nessa cadeia, o que fica fora desta decisão.

## Decisão

**No pull request roda só o portão rápido:** build, testes, formato, segredos, análise estática,
teto do pull request, atribuição nos commits, serviço de linguagem e navegador. O job "Portão do
pull request" agrega esses jobs e é o único check obrigatório de
`.github/workflows/verify-code.yml`.

**O agendamento diário no main e a execução manual, antes de fechar uma fase, rodam também a régua
pesada:** a mutação de cada módulo crítico inteiro, a construção reproduzível, a partida sem rota de
rede, a pasta do serviço reproduzível, a prova da régua e as duas auditorias de pacote vulnerável.
O `trivy`, que também confere a configuração, sai do pull request inteiro; o segredo continua no
portão, pelo `gitleaks`.
O merge no main não roda nenhum deles.

**Pacote vulnerável não reprova pull request.** A auditoria roda no agendamento, e o dependabot
abre a atualização semanal.

A régua fica congelada: nada novo em CI, mutação ou ferramenta de verificação, salvo simplificar ou
remover. Mover um job entre o pull request e a régua noturna exige nova decisão.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Mutação do diff no pull request | Ocupa máquinas e reprova o que a noturna pega |
| Reescrever os passos pesados mais rápidos | Muda a régua; o gatilho resolve sem tocar nela |
| Uma regra de branch por job | Cada job que muda de nome exige editar a regra junto |

## Consequências

O defeito que só a régua pesada pega aparece no dia seguinte ao merge, já no main. A mutação
reprovada à noite abre a issue do módulo, como na 0059, e qualquer reprovação da noturna ou da
execução manual no main abre ou comenta a issue "main vermelho na régua noturna". Antes de fechar
uma fase, a execução manual tem de passar.
A execução manual ocupa as máquinas com centenas de frações de mutação e atrasa em cerca de 20
minutos o pull request aberto no mesmo período.

## O que reabre

Defeito que a régua pesada pegou à noite e que chegou a uma entrega, ou execução agendada
vermelha por mais de uma semana sem correção.
