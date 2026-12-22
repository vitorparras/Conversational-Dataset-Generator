# 0090 — A conferência dos exemplos lê também o lote em revisão

> Decisão vigente. 2026-12-21. Substitui a 0064 quanto a o ensaio ser a única leitura no escopo do
> sistema.

## Contexto

A [0064](0064-ensaio-le-no-escopo-do-sistema.md) deixou só o ensaio de recuperação ler o acervo no
escopo do sistema, o único que mostra o lote não aceito, e pediu decisão própria para um caminho
novo. O exemplo de um verbete do glossário ou de uma categoria da taxonomia não pode ser trecho do
material: ele aparece em tela e em arquivo, fora da leitura registrada. Procurado só nos lotes
aceitos, um trecho copiado de um lote em revisão passaria, e continuaria exposto depois do aceite
(issues #1463 e #1465).

## Decisão

**A conferência dos exemplos do glossário e da taxonomia lê o material no escopo do sistema,
inclusive o de lote em revisão.** Ela compara em memória, registra cada leitura na cadeia de
custódia como do sistema e nunca mostra o texto a ninguém. O resto da 0064 continua valendo.

## Alternativas recusadas

- **Procurar só nos lotes aceitos.** Deixaria passar o exemplo tirado de um lote em revisão, que é
  o caso que a conferência existe para pegar.
- **Conferir de novo no aceite do lote.** O exemplo ficaria exposto durante toda a revisão.

## Consequências

- A recusa diz que o exemplo aparece no material, ou em qual categoria, e nunca o texto nem o item.
- `ExampleCheck` é o único arquivo que ganha o escopo. `ContentScopeTests` reprova qualquer outro
  que o abra sem estar na lista.
- Piora: um segundo caminho abre conteúdo nesse escopo, agora sobre a produção, e não sobre uma
  cópia. O escopo não separa o estado do lote, então o item de lote aberto ou rejeitado que ainda
  não foi esvaziado também é lido.
- Piora: a cadeia de custódia ganha um evento por texto lido, inclusive de lote que ninguém aceitou.
  As leituras de até 500 itens entram numa transação só, antes de abrir o primeiro texto, e quem
  grava na cadeia nesse momento espera. O exemplo achado cedo deixa registrada a leitura de texto que
  não chegou a ser aberto.

## O que reabre esta decisão

Se a conferência passar a mostrar, guardar ou enviar algum trecho do que leu, ou se outra leitura do
acervo pedir o escopo do sistema.
