# 057 — Abrir o envio numa instalação nova

> Operacional. 2026-12-04.

Numa instalação nova o envio fica fechado por falta do ensaio de recuperação: a
[decisão 0014](../decisoes/0014-custodia-da-chave-mestra.md) o pede antes do
primeiro dado real, e ele precisa de uma amostra cifrada para abrir. O `submit-recovery-sample`
grava essa amostra: uma conversa sintética fixa, que vem no executável e passa pelo fluxo normal de
envio, com a porta ainda fechada. Nenhum outro material entra por ele.

## A ordem

Antes: o esquema ([016](016-migracao-do-esquema.md)), a custódia da chave
([024](024-arquivos-de-custodia-da-chave.md)), o certificado
([025](025-certificado-do-canal-cifrado.md)), a primeira pessoa
([028](028-criar-primeira-pessoa.md)) e um domínio ([027](027-criar-dominio.md)).

| # | Comando | Onde | Credencial do banco |
|---|---|---|---|
| 1 | `submit-recovery-sample --domain <id> --person <id>` | produção | aplicação |
| 2 | `copy-data --to <pasta>` ([005](005-backup.md)) | produção | dono |
| 3 | `migrate` em banco novo | ambiente limpo | dono |
| 4 | `restore-load <pasta> <sequência> <digest>` ([006](006-restauracao.md)) | ambiente limpo | aplicação |
| 5 | `rehearse-recovery` ([004](004-perda-da-chave.md)) | ambiente limpo | aplicação |
| 6 | `record-recovery-test --receipt "<recibo>"` ([035](035-registro-do-ensaio.md)) | produção | dono |

O passo 1 leva, depois dos dois ids, os mesmos argumentos e a mesma senha com que o núcleo parte em
[023](023-iniciar-o-nucleo-publicado.md), porque sobe o serviço de linguagem para analisar a
amostra. Ele não abre a porta HTTP e termina sozinho. O id do domínio e o da pessoa são os que
`create-domain` e `create-person` disseram.

O passo 2 imprime a linha do passo 4 pronta, e o 5 imprime o recibo do 6. O 5 usa a cópia de guarda
da chave, dos rótulos e das épocas; numa demonstração, que não tem cópia de guarda, os arquivos de
custódia servem.

O teste que percorre estes passos por processo (`NewInstallationProcessTests`) parte de bancos já
migrados; o passo 3 não é coberto por ele.

Risco aceito: o passo 5 não tem trava contra a produção. Rodado lá, ele lê o conteúdo no escopo
do sistema, como faria na cópia
([decisão 0064](../decisoes/0064-ensaio-le-no-escopo-do-sistema.md)).

Quando o passo 6 sai com 0, o envio está aberto. Inicie o núcleo.

## O que fica no acervo

Um lote sintético, com o texto já sanitizado, à espera da revisão da amostra como qualquer outro.
Não o rejeite antes do passo 2: a rejeição apaga o que o ensaio abriria. Repetir o comando grava
outro lote; depois de um deles ser aceito, a repetição é recusada como arquivo já recebido.

## Ver o lote nas telas

O lote do passo 1 já aparece nas telas da curadoria, antes dos passos 2 a 6. Vê-lo pede a
concessão do domínio com a função de curadoria, pelo comando de [058](058-conceder-dominio.md), com
a credencial de dono:

```
./Core.Host grant-domain --person <nome> --domain <nome> --function "Curadoria do acervo" --until AAAA-MM-DD --purpose <texto> --term <referência>
```

Quem a recebe tem no cadastro uma função de domínio, nunca Administração técnica nem Auditoria; se
a primeira pessoa foi da Administração técnica, a curadoria entra por `/pessoas/nova`
([029](029-pessoas-pela-rota.md)). O núcleo parte com `Ingestion:ReviewSampleSize`
([060](060-configuracao-do-nucleo.md)), sem o qual o sorteio da amostra é recusado. A pessoa entra,
abre `/lotes`, o lote e, nele, a revisão da amostra, que sorteia os itens.

**Percorrido** em 2026-12-13 (#1027), no Windows 11, com o banco do compose e o núcleo pelo comando
do README, em demonstração e sem SQL à mão: `migrate`, `create-person` com a Curadoria do acervo,
`create-domain`, o passo 1, `grant-domain` e a partida. Em `/lotes`, o lote "Em curso", com o
domínio, quem enviou e o recibo. No lote: procedência declarada e guardada selada, sem reenvio, 2
itens de conversa, 2 trechos pseudonimizados e nenhum removido ou preservado, nada replicado, os 2
itens sanitizados pelos quatro passos sem edição e os marcadores de pessoa e de autor. Na revisão,
"Não sorteada" com o tamanho declarado; depois do sorteio, "Em revisão", com os 2 itens (o lote é
menor que o tamanho) no texto pseudonimizado, a revisão na ordem dos itens e a aprovação só depois
de todos revisados. O lote não foi revisado nem aprovado.

## Códigos de saída do passo 1

- **0**: amostra gravada; a saída diz o lote.
- **29**: o envio recusou, e a saída diz por quê (domínio sem rótulo, pessoa desativada, análise
  indisponível). Corrija e repita.
- **30**: o banco caiu durante o envio.
- **69** e **78**: conferência da partida (inclui banco fora do ar) ou configuração recusada,
  como em 023.
