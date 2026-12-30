# Fase 8 — Concordância

> Norma vigente. 2026-10-04.

Medir concordância exige que o mesmo item tenha sido anotado por mais de uma pessoa, e isso não
acontece por acaso: a sobreposição é atribuída de propósito, com proporção declarada. Medir o que
por sorte coincidiu transforma a amostra em amostra de conveniência, e a métrica deixa de dizer o
que parece dizer.

Entram a atribuição com sobreposição, o cálculo por domínio, e a arbitragem que resolve a
divergência. O protocolo de anotação, a definição das medidas e a leitura dos resultados já estão
escritos em `docs/pesquisa/`; esta fase os torna executáveis dentro da ferramenta, que é o que a
decisão [0006](../decisoes/0006-dominios-coexistem.md) exige ao recusar comparação feita à mão.

Aqui existe apenas um domínio anotado. A comparabilidade entre domínios é construída agora e só é
exercida quando houver um segundo assunto, que a [0081](../decisoes/0081-um-dominio-por-agora.md)
deixa como trabalho futuro — e esse intervalo é o risco conhecido desta ordem.

## O que precisa estar pronto antes

A [fase 7](007-anotacao.md), e especificamente as garantias
[010](../requisitos/010-sugestao-nao-e-anotacao.md) e
[011](../requisitos/011-anotacoes-independentes.md). Sem elas a medida roda, devolve número alto e
não autoriza conclusão alguma: mede conformidade com a sugestão ou com o colega, não concordância.

## Critério de término

1. [013](../requisitos/013-concordancia-comparavel.md) é verificado, inclusive a reprodutibilidade
   a partir dos mesmos dados.
2. O cálculo, aplicado a um conjunto sintético com resposta conhecida, devolve o valor conhecido.
3. [012](../requisitos/012-divergencia-arbitrada.md) é verificado: a resolução registra o que foi
   escolhido, por quem e contra o quê.
4. A concordância é calculável também desconsiderando rótulos que vieram de sugestão aceita sem
   alteração, conforme [010](../requisitos/010-sugestao-nao-e-anotacao.md).
5. A proporção de itens com mais de uma anotação é consultável, e resulta de regra declarada.
6. Mudar a taxonomia havendo anotação feita é bloqueado até existir a decisão que a decisão
   [0004](../decisoes/0004-taxonomia-configuravel.md) exige para esse caso.

## Resultado

Fase concluída em 2026-12-27. Código e verificação entregues em 2026-12-25, com a [régua pesada](https://github.com/vitorparras/Conversational-Dataset-Generator/actions/runs/51802710819)
verde na execução manual sobre o `5cca91df6`, o main final de código: 218 jobs aprovados, nenhum
reprovado e 4 pulados, que não valem para execução manual. Os alertas do CodeQL, do Dependabot e do
SonarCloud estão zerados nesse commit. A
[revisão de segurança](../operacao/063-revisao-de-seguranca-da-fase.md) está feita.

- Medição final da campanha encerrada (#1540): é sempre guardada, por menor que seja a diferença
  para a anterior, e o parecer pode ficar pronto. Se a base mudou menos que o limite, o alfa sai
  escondido. A [0096](../decisoes/0096-medicao-final-da-campanha-encerrada.md) diz o que ainda se
  descobre por ela. Em casos raros, as três telas somadas ainda devolvem até 3 itens, ou de 1 a 4
  quando um item lido foi esvaziado; a conta de cada caso está na
  [0098](../decisoes/0098-item-esvaziado-e-proporcao-no-andamento.md), e a frequência do item
  esvaziado, na [0106](../decisoes/0106-esvaziados-fora-do-parecer-e-do-andamento.md). A
  [0117](../decisoes/0117-residuo-do-item-esvaziado.md) mediu esse caso de novo, com grupo maior, e a
  [0118](../decisoes/0118-aviso-de-que-o-total-ja-foi-maior.md) o aceita.
- Quem alcança a medição e o Andamento de um domínio: só quem tem a Avaliação nele, como diz o
  [029](../requisitos/029-metrica-sem-texto.md). A recusa à Arbitragem do mesmo domínio tem teste nas
  duas telas (#1556) e no parecer (#1555), e a função que as rotas da medição e do parecer pedem tem
  teste próprio (#1559).
- Analisadores nos testes: 25 achados, todos corrigidos no código dos testes, sem supressão nova
  (#1555), como pede a [0076](../decisoes/0076-analisadores-nos-testes-ao-fim-da-fase.md).
- Régua noturna: passou em 25/12 no main (`6fa130894`, execução 51777958388), a primeira noite com
  a divisão da [0095](../decisoes/0095-argumento-fora-da-regua-e-partes-pelo-tempo.md). Ela roda
  mutação, segurança e construção, e não os testes comuns nem o navegador. A parte mais longa levou
  19,5 dos 20 minutos do teto, então um corte por tempo ainda pode acontecer. Não substitui a
  execução manual citada acima.
- Medir e emitir parecer fecharam a fase sem limite de repetições. O limite veio na fase 9 (#1563) e
  está no [modelo de ameaça](../arquitetura/023-modelo-de-ameaca.md).
- ASVS nível 2: a fase não acrescentou item à
  [lista ASVS](../arquitetura/024-lista-asvs-nivel-2.md). Os que ela tocou e a
  revisão de segurança conferiu continuam cobertos: V2.3.3, V2.3.4, V8.2.1, V8.2.2, V8.2.3, V8.3.1,
  V8.4.1, V15.3.3, V16.3.2 e V16.5.3.
- Números que as telas somadas devolviam: corrigidos quatro casos (#1561). O item esvaziado (#1550),
  as poucas divergências ainda abertas (#1549) e a repetida que divergiu e já fora resolvida (#1558)
  passam a se esconder. O andamento deixa de mostrar a proporção declarada (#1554). O custo e o que
  ainda sobra estão na [0098](../decisoes/0098-item-esvaziado-e-proporcao-no-andamento.md).

**A #1499, exigida antes do uso real, está concluída** ([fase 9](009-exportacao.md)): a conferência
do exemplo do verbete corre em segundo plano, e a gravação com 1 mil e 30 mil itens, o volume
esperado por domínio, cabe nos 10 segundos aceitos. O envio de 500 conversas também cabe (#1518). Os
tempos, e o que a medida não cobre, estão na [016](../arquitetura/016-telas-ingestao-e-acervo.md).

Fica para a [fase 10](010-isolamento-e-maquina-nova.md) a tela de marcar o trecho (#1474), sem a qual a
medição guardada deixa as anotações de trecho fora, contadas.

## O que destrava

A exportação pode declarar a qualidade do que exporta. Dataset anotado sem medida de concordância é
dataset cuja confiabilidade quem recebe não tem como avaliar — e, por isso, não tem como usar.
