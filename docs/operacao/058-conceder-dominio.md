# 058 — Conceder domínio a uma pessoa

> Operacional. 2026-12-06.

Quem não é da Administração nem da Auditoria só vê um domínio, e só alcança as telas de lote,
esvaziamento, sanitização e reversão dele, se tiver concessão vigente nesse domínio. No dia a dia,
quem tem a Curadoria do acervo no domínio concede, renova e revoga pela tela `/concessoes`. A
primeira concessão de um domínio novo nasce de um comando rodado uma vez, porque sem ela ninguém
tem a Curadoria ali; o comando usa a credencial de dono ([010](010-credencial-de-dono-do-banco.md))
e a configuração de `migrate` ([016](016-migracao-do-esquema.md)):

```
./Core.Host grant-domain --person <nome> --domain <nome> --function <função> --until AAAA-MM-DD --purpose <texto> --term <referência>
./Core.Host revoke-domain-grant --person <nome> --domain <nome>
```

A concessão vale até o fim do dia de `--until`, no fuso do servidor, e é obrigatória. Só se concede
a pessoa ativa. `--purpose` é a finalidade em palavras, até 500 caracteres, e `--term` é a
referência ao termo que a pessoa assumiu ([006 de privacidade](../privacidade/006-acesso.md)): até
64 letras, dígitos e os sinais `. _ / -`, para que não caiba nome. Os dois são obrigatórios.

`--function` é a função da pessoa naquele domínio, também obrigatória: `Anotação`, `Arbitragem`,
`Curadoria do acervo` ou `Avaliação`. A mesma pessoa pode anotar num domínio e curar em outro; em
cada um vale a função da concessão de lá. Administração técnica e Auditoria não têm domínio: o
banco recusa concessão a quem tem uma delas no cadastro. A concessão feita antes dessa exigência
fica sem função e vale com a função do cadastro até o prazo.

A tela lê as concessões a cada pedido: a revogação, o fim do prazo e a desativação da pessoa cortam
o acesso no pedido seguinte, sem reiniciar o núcleo. Dois `grant-domain` iguais ao
mesmo tempo gravam um só.

## A tela

A tela mostra as concessões do domínio de trabalho, menos as de quem a abre: vigentes, vencidas e
revogadas, com o filtro `?situacao=` no endereço. Ela pede as mesmas informações do comando e
recusa no campo o que falta. O prazo vai no máximo até `Access:GrantMaximumDays` dias a partir de
hoje, e a concessão que termina em até `Access:GrantNoticeLead` dias aparece como "Vence em breve"
([060](060-configuracao-do-nucleo.md)). Ninguém concede acesso a si: o banco recusa a linha em que
quem concede é quem recebe.

Revogar pede confirmação em página própria e encerra todas as sessões da pessoa; ela entra de novo
e segue nos outros domínios. A revogação pelo comando também encerra a sessão: no pedido seguinte,
o núcleo fecha a sessão aberta antes da última revogação da pessoa.

## Renovar

Renovar é conceder de novo. Pela tela, a concessão vigente termina na hora e uma nova vale até o
dia escolhido, sem encerrar a sessão. Pelo comando, com uma concessão vigente, `grant-domain`
recusa: revogue antes ou espere o fim do prazo. Cada concessão é uma linha nova; a antiga fica no
histórico.

## O que fica registrado

A tabela `public.domain_grant` só cresce. Ela grava quando se concedeu e quando se revogou; pela
tela, também a pessoa que concedeu e a que revogou, que pelo comando ficam em branco. A única
mudança aceita numa linha é a revogação, uma vez. Nem o dono apaga ou altera uma
concessão, nem a finalidade, o termo e a função dela. A tabela entra na cópia de dados ([005](005-backup.md))
e na restauração ([006](006-restauracao.md)).

A concessão e a revogação entram na cadeia de custódia na mesma transação da linha, com a pessoa
como autora quando vêm da tela e o sistema quando vêm do comando: o evento leva o número da
concessão e, na concessão, a referência ao termo; a finalidade fica só na tabela. Se a
cadeia recusar o evento, nada é gravado. As concessões feitas antes dessa exigência ficam sem
finalidade nem termo e sem evento, valem até o prazo e podem ser revogadas; a revogação delas gera
evento. A saída do comando não traz o nome da pessoa, o do domínio nem a finalidade.

## Códigos de saída

- **0**: concedido ou revogado.
- **44**: recusado, nada gravado: pessoa ou domínio sem esse nome, pessoa desativada, dia já
  passado, concessão já vigente (para conceder) ou nenhuma vigente (para revogar), finalidade em
  branco ou longa demais, termo fora do formato, função que não é de domínio, pessoa com
  Administração técnica ou Auditoria no cadastro, ou a cadeia recusou o evento.
- **45**: o banco não respondeu.
- **78**: faltou `--person` ou `--domain`, um deles veio repetido, ou, para conceder, faltou ou veio
  repetido `--function`, `--until`, `--purpose` ou `--term`, ou `--until` não veio como AAAA-MM-DD.
