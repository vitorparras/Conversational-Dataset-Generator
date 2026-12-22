# 0064 — O ensaio de recuperação lê as amostras no escopo do sistema

> Decisão substituída por [0090](0090-conferencia-dos-exemplos-le-lote-em-revisao.md) quanto a o ensaio
> ser a única leitura no escopo do sistema. 2026-12-05. Abre uma exceção na regra do escopo do
> sistema da migração 0035.

## Contexto

A migração `core/src/Core.Persistence/Migrations/Sql/0035-content-in-batch.sql` esconde o texto
e o mapa de um lote que não foi aceito de toda leitura, menos do escopo do sistema. Esse escopo
ficou para quem só embrulha chave de novo ou copia linhas, e para nenhum caminho que lê o acervo.
O ensaio de recuperação da [0014](0014-custodia-da-chave-mestra.md) lia com o escopo do domínio.
Numa instalação nova, a única amostra cifrada é a do `submit-recovery-sample`
([operacao/057](../operacao/057-abrir-o-envio-numa-instalacao-nova.md)), e o lote dela fica aberto
à espera da revisão. O ensaio não via nada e recusava o recibo, e o envio não abria nunca (issue
#862).

## Decisão

**O ensaio de recuperação lê as amostras no escopo do sistema, seja qual for o estado do lote.**
É a única leitura do acervo que passa por esse escopo. Toda outra leitura continua só com o lote
aceito.

## Alternativas recusadas

- **Aceitar sozinho o lote da amostra.** Deixaria no acervo um lote aceito sem revisor.
- **Mandar aceitar o lote antes da cópia.** A revisão pede tela com concessão de domínio (#112), e o
  caminho deixaria de ser só de comandos.

## Consequências

- O ensaio roda sobre a cópia, abre o conteúdo em memória e o descarta logo. Não mostra nada e não
  grava leitura, como antes. O que muda é que um lote aberto ou rejeitado da cópia também entra na
  amostra.
- Piora: o escopo do sistema, até aqui só de quem não abre conteúdo, passa a ter um caminho que
  abre. `RecoveryRehearsal` é o único que o declara para ler; um caminho novo que o use precisa de
  decisão própria.
- O comentário da migração 0035 não muda: a migração já aplicada é conferida pelo hash, e mudar o
  arquivo faria toda base existente ser recusada. Esta decisão prevalece sobre o trecho dela que
  diz que nenhum caminho de leitura do acervo declara o escopo.

## O que reabre esta decisão

Se o ensaio passar a rodar sobre a produção, e não sobre uma cópia, ou se outra leitura do acervo
pedir o escopo do sistema.
