# 0125 — A leitura por trecho é gravada inteira, com a marca de que o item foi lido

> Decisão vigente. 2027-01-01.

## Contexto

Numa sequência rotulada, a anotação é de trecho ([0005](0005-unidades-de-analise.md)). Gravado um a
um, nada dizia quando a pessoa tinha terminado o item, que ficava na fila mesmo depois de marcado. E
quem lia e não achava nada a marcar não tinha o que gravar. Item sem trecho e item não lido ficavam
iguais, e comparar duas leituras exige saber que as duas acabaram.

## Decisão

**A pessoa grava o item de uma vez: uma leitura concluída, com todos os trechos dela ou nenhum.**

- A leitura é uma linha em `content.span_reading`: quem leu, qual item, em que campanha e versão da
  taxonomia. Cada trecho é uma anotação que aponta para ela, com o próprio rótulo.
- Zero trechos é resposta: li e não há o que marcar. Quem não conseguiu decidir grava o motivo na
  leitura, que vale para o item inteiro, sem trecho.
- A leitura tem evento próprio na cadeia, e cada trecho tem o dele. Tudo entra na mesma transação:
  um trecho recusado, ou o texto mudado, recusa a leitura inteira.
- Trechos podem se sobrepor. Recusam-se só dois com os mesmos limites.
- O que tira o item da fila é a leitura, não o trecho. Se o texto muda, a leitura fica marcada como
  desatualizada, e o item volta a quem o leu.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Gravar trecho a trecho, sem fim declarado | Não se sabe se a pessoa terminou nem se achou nada |
| Uma anotação sem trecho para dizer "nada a marcar" | Entraria nas contagens como rótulo que ninguém deu |
| Deduzir a leitura da abertura do texto | Abrir não é concluir |
| Criar leitura para os trechos antigos | Diria que alguém concluiu um item sem ter dito isso |

## Consequências

- **Piora:** a pessoa só grava no fim. O que marcou antes disso precisa de rascunho.
- **Piora:** a rota JSON troca o campo de um trecho por uma lista, e quem envia o antigo é recusado.
- O trecho gravado antes desta decisão fica sem leitura, e o item dele continua na fila de quem o
  marcou.
- Uma leitura tem até 500 trechos, porque cada um é um evento e a cadeia espera por todos.
- Corrigir uma leitura válida ainda não existe: gravado, o item sai da fila. Nada no banco impede
  uma segunda leitura da mesma pessoa.

## O que reabre esta decisão

Haver anotação por trecho fora da sequência rotulada, ou a pessoa precisar corrigir uma leitura que
continua válida.
