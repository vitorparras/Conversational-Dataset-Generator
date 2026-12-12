# 063 — Revisão de segurança da fase

> Operacional. 2026-12-10.

Antes de uma fase ser declarada concluída no [roadmap](../roadmap/README.md), junto da execução
manual da régua pesada, o dono do repositório faz a revisão de segurança dela. Cabe numa página,
responde às quatro perguntas abaixo com evidência e fica fora do repositório, como os itens ASVS
ainda pendentes, porque pode citar achado aberto. O repositório guarda só o resultado: os alertas
zerados e os itens ASVS cobertos, cada um na [lista ASVS](../arquitetura/024-lista-asvs-nivel-2.md)
com o teste que o prova.

## As quatro perguntas

**Que ameaças a fase trouxe?** Cada uma vira linha do
[modelo de ameaça](../arquitetura/023-modelo-de-ameaca.md), com a defesa e o teste. Ameaça sem
teste não entra no modelo: vira issue, e a revisão cita a issue.

**Os alertas estão zerados?** No commit revisado, nenhum alerta aberto do CodeQL nem do
Dependabot, e nenhum ponto de atenção do SonarCloud sem triagem. O SonarCloud é informativo, e
a triagem dos pontos de atenção é feita aqui, um a um, no próprio SonarCloud: corrigido, ou
marcado seguro com o motivo.

**Os analisadores acharam algo nos testes?** O código de teste do núcleo compila sem analisadores
no dia a dia ([0076](../decisoes/0076-analisadores-nos-testes-ao-fim-da-fase.md)). Na revisão,
`dotnet build core/Core.slnx -p:RunAnalyzers=true` os roda uma vez, e cada achado é corrigido ou
vira issue, que a revisão cita.

**Que itens do ASVS a fase fechou?** Cada item entra na
[lista ASVS](../arquitetura/024-lista-asvs-nivel-2.md) com o teste que o prova, e a revisão diz
quantos faltam depois dela.

## O modelo

```
# Revisão de segurança — <fase>

> Descrição. AAAA-MM-DD.

Commit revisado: <hash>. Régua pesada: <execução manual que passou>.

## Ameaças novas
| Ameaça | Teste ou issue |

## Alertas
CodeQL: 0 abertos. Dependabot: 0 abertos. SonarCloud: <n> pontos triados, 0 sem triagem.
Dispensados nesta fase: <alerta, motivo>.

## Analisadores nos testes
<n> achados: <corrigidos> corrigidos, <issues> em issue.

## ASVS
Itens fechados: <ids>. Faltam: <n>.
```

Achado que a revisão não fecha impede a fase de ser declarada concluída.
