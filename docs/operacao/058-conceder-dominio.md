# 058 — Conceder domínio a uma pessoa

> Operacional. 2026-12-06.

Quem não é da Administração nem da Auditoria só vê um domínio, e só alcança as telas de lote,
esvaziamento, sanitização e reversão dele, se tiver concessão vigente nesse domínio. Enquanto não
há tela de concessão (#112), ela nasce de um comando rodado uma vez, com a credencial de dono
([010](010-credencial-de-dono-do-banco.md)) e a configuração de `migrate`
([016](016-migracao-do-esquema.md)):

```
./Core.Host grant-domain --person <nome> --domain <nome> --until AAAA-MM-DD
./Core.Host revoke-domain-grant --person <nome> --domain <nome>
```

A concessão vale até o fim do dia de `--until`, no fuso do servidor, e é obrigatória. Só se concede
a pessoa ativa. A tela lê as concessões a cada pedido: a revogação, o fim do prazo e a desativação
da pessoa cortam o acesso no pedido seguinte, sem reiniciar o núcleo. Dois `grant-domain` iguais ao
mesmo tempo gravam um só.

## Renovar

Renovar é conceder de novo. Com uma concessão vigente, `grant-domain` recusa: revogue antes ou
espere o fim do prazo. Cada concessão é uma linha nova; a antiga fica como estava.

## O que fica registrado

A tabela `public.domain_grant` só cresce. O comando grava quem concedeu e quando, quem revogou e
quando; a única mudança aceita numa linha é a revogação, uma vez. Nem o dono apaga ou altera uma
concessão. A tabela entra na cópia de dados ([005](005-backup.md)) e na restauração
([006](006-restauracao.md)). A concessão ainda não gera evento na cadeia de custódia (#112). A saída
do comando não traz o nome da pessoa nem o do domínio.

## Códigos de saída

- **0**: concedido ou revogado.
- **44**: recusado, nada gravado: pessoa ou domínio sem esse nome, pessoa desativada, dia já
  passado, concessão já vigente (para conceder) ou nenhuma vigente (para revogar).
- **45**: o banco não respondeu.
- **78**: faltou `--person` ou `--domain`, um deles veio repetido, ou faltou `--until`, ou ele não
  veio como AAAA-MM-DD.
