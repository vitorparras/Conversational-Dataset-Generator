# 006 — Restauração

> Operacional. 2026-10-04.

Restaurar é devolver o acervo ao estado da cópia **sem alterar a ordem da sequência de eventos**. A
ordem não é detalhe de armazenamento: cada evento carrega o resumo do anterior, e verificar é
recalcular a sequência a partir dessas ligações. Reinserir eventos em outra ordem produz cadeia que
não fecha — e, embora a [verificação da custódia](../privacidade/005-verificacao-da-custodia.md)
saiba separar dano acidental de adulteração, isso depende de janela operacional que explique o dano.
Restauração malfeita e sem registro é dano sem explicação.

## Antes de restaurar

Não restaure sobre a instalação afetada. Restaure em ambiente separado, confira, e só então decida
o que fazer com o original — que fica intacto até lá, porque é a única evidência do que aconteceu.

Tenha em mão o topo da cadeia anotado fora do conjunto ([005](005-backup.md)) e a taxonomia da
versão correspondente. Abra a janela antes de começar: quem restaura, de qual cópia, por quê.

## O procedimento

1. Crie o banco novo pelo `migrate` e, sem escrita, carregue a cópia (revogação após a etiqueta)
2. Confira que cada evento conserva o número de sequência e o resumo do antecessor que tinha na
   cópia. A ordem a preservar é a **registrada** — nem a de inserção física, nem a do horário
3. Percorra a sequência da origem ao topo e compare o valor obtido com o anotado fora
4. Confira a contagem de eventos por item: remoção no fim da sequência não deixa elo quebrado
5. Confira que as garantias do servidor voltaram — política de linha com `FORCE`, permissão de
   coluna, gatilho de imutabilidade. Restauração que recria tabela sem elas devolve o dado e perde a
   garantia, e é a falha mais silenciosa deste procedimento
6. Carregue a taxonomia e confira que todo rótulo gravado existe nela
7. Só então libere a escrita, e feche a janela com o resultado

O `restore-load <pasta> <sequência> <digest>` faz o 1, o 2, o 3 e o 5 em banco novo, com a
credencial da aplicação, sem a chave mestra; sequência e digest são o topo do `copy-data`. Sai com
0 só se tudo fechou, grava o evento `restored` e, se algo recusar, diz qual versão, tabela ou evento
divergiu, sem valor algum. Confere também com os eventos da cadeia o pedido, a decisão, a produção
fechada, a liberação e a entrega da exportação; o pedido, a autorização e a revelação da reversão; a
campanha, a atribuição, a anotação, a leitura por trecho, a divergência, a resolução, a medição, o
parecer e o exemplo retirado; a mudança de configuração, o lote, o relato de dado pessoal, o
deslocamento das datas e o esvaziamento de item; e o verbete, a dúvida e a decisão de critério.
Banco recusado se refaz com `migrate`. Os passos 4, 6 e 7 são seus.

### O que cada recusa quer dizer

- **Versão diferente** (`a cópia: versão …; o banco: versão …`): a cópia saiu de outra versão do
  sistema. Não acusa ninguém: carregue-a com a versão que a fez, ou copie de novo depois do
  `migrate` na origem.
- **Linha que não confere com os eventos**: uma linha mudou, sobra ou falta, ou não tem o evento
  dela. Conserve a cópia e a origem e siga [009](009-incidente-cadeia-quebrada.md), que separa as
  causas.

Cópia aceita não quer dizer tudo conferido. No verbete, na dúvida e na decisão de critério, e nas
tabelas sem evento, a restauração não vê
([0122](../decisoes/0122-evento-de-verbete-duvida-e-criterio.md)):

- **Linha de antes de haver evento**: é conferida só pela contagem e pelo último número. Alterada,
  ou trocada por outra com a contagem igual, não é vista.
- **Conteúdo** trocado com o autor e o número iguais, como o sentido de um verbete.
- **Resposta da dúvida**: qual verbete a respondeu, e o estado do verbete.
- **Marcador, mapa de reversão, origem do lote e as duas de replicação**: a linha trocada, a mais ou
  a menos que o banco aceite.

### Quando a recusa é em `content.date_shift`

Uma linha de `content.date_shift` sem o evento date_shift_drawn do domínio não vem de uso normal: o
sorteio das datas grava os dois juntos. O `restore-load` a recusa com `a tabela content.date_shift
não confere com os eventos da cadeia`, e copiar de novo não resolve, porque o evento também falta na
origem. Conserve a cópia e a origem, não refaça a instalação de onde a cópia saiu e siga
[009](009-incidente-cadeia-quebrada.md), que começa por congelar e separa as causas.

## O que nunca se faz

Reinserir eventos por consulta ordenada por horário, reescrever número de sequência, ou reconstruir
ligação que não fechou. Qualquer uma das três produz cadeia válida e falsa.

## Quem restaura não lê conteúdo

A [política de acesso](../privacidade/006-acesso.md) não concede conteúdo à administração técnica, e
restaurar é trabalho dela. Todas as conferências acima se fazem sobre estrutura, contagem e resumo:
nenhuma exige abrir texto. Procedimento que precise ler material para validar restauração está
pedindo acesso que a política nega.

## A restauração é um evento

Ela não desaparece depois de dar certo: um evento novo declara o que foi restaurado, de qual cópia,
o veredito e qual era o topo antes e depois. Janela aprovada não é restauração aprovada: vale o
`restored`. Restauração silenciosa deixa um salto que a próxima verificação trata como incidente. Se
a cadeia não fechar, pare aqui e siga [009](009-incidente-cadeia-quebrada.md).

O `rehearse-restore --seal '<selo>'` confere os elos, o selo anotado fora ([005](005-backup.md)) e
as garantias do catálogo, sem abrir texto, e grava restore_rehearsed. Saídas: 0; 33, falhou ou a
cadeia não aceitou o evento; 34, selo ilegível; 35, sem banco; 78, configuração recusada. A
amostra cifrada fica fora do ensaio: a primeira partida a confere, com a chave do host.
