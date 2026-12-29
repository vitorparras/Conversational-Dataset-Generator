# 0114 — Adulteração registrada bloqueia todos os domínios até a Curadoria de cada um decidir

> Decisão vigente. 2026-12-28.

## Contexto

Acervo com quebra classificada como adulteração não volta a exportar sem decisão escrita
([verificação da custódia](../privacidade/005-verificacao-da-custodia.md)). Faltava dizer onde isso
se escreve e o que impede a saída até lá. A cadeia quebrada não aceita esse registro: ela só recebe
as verificações. E, depois de restaurada a cópia boa, a conferência passa e nada lembra que houve
adulteração.

## Decisão

**A Administração técnica registra a adulteração, com o protocolo do documento que a concluiu.
Enquanto a Curadoria de um domínio não registra a decisão de voltar, esse domínio não exporta.**

- **O registro bloqueia todos os domínios**, porque a cadeia é uma só. A Curadoria de cada um libera
  só o seu.
- **Quem registrou a adulteração não registra a decisão**, mesmo que mude de função depois. O banco
  recusa.
- **O registro não pede prova de restauração:** vale o documento citado. Mas a cadeia só recebe o
  evento quando confere.
- **Produção em andamento espera e segue sozinha depois da decisão**, com todas as conferências
  refeitas. Aprovação que venceu na espera para a produção.
- **A decisão vale para o que a pessoa leu.** Se outra adulteração entrou depois, a tela pede nova
  leitura. Adulteração registrada depois da decisão volta a bloquear todos.
- **Os dois atos ficam só na cadeia de custódia**, com quem, quando e o protocolo. Nenhum se apaga.
- **A Curadoria decide numa página própria**, com link na produção bloqueada. A Custódia continua só
  para a Administração técnica e a Auditoria.

**Se ninguém registrar, nada bloqueia.** Restaurada a cópia boa, a exportação volta sem ato extra: o
sistema não conclui sozinho que houve má-fé.

## Alternativas recusadas

| Opção | Por quê |
|---|---|
| Bloquear sozinho em toda quebra | Falha de disco ou de verificador pararia a saída como se fosse má-fé |
| Bloquear só o domínio do evento quebrado | A cadeia é uma só, e dali em diante todo evento é suspeito |
| Uma decisão que libera todos os domínios | Cada Curadoria responde só pelo seu acervo |
| A mesma pessoa registrar e decidir | Uma pessoa sozinha abriria e fecharia o caso |
| Parar de vez a produção em andamento | Obrigaria a novo pedido e nova aprovação do mesmo conjunto |
| Guardar o estado fora da cadeia | Seriam duas fontes, e a de fora se altera sem deixar marca |

## Consequências

- Domínio sem Curadoria não volta a exportar até ter uma. Se quem registrou é a única pessoa da
  Curadoria, outra precisa receber a função.
- Um registro por engano para todos os domínios, e só as decisões o desfazem, uma por domínio.
- Restaurar uma cópia anterior ao registro o perde, e o bloqueio some com ele. Registrar de novo é
  passo da [operação](../operacao/009-incidente-cadeia-quebrada.md); o sistema não avisa.

## O que reabre esta decisão

Uma instalação com cadeias separadas por domínio, ou uma restauração em que se perca o registro sem
ninguém notar.
