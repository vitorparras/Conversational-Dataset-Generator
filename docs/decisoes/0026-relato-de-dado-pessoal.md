# 0026 — Dado pessoal que escapa é reportado por quem anota

> Decisão substituída por [0085](0085-a-curadoria-decide-o-relato.md) quanto a quem decide o
> relato e à justificativa. 2026-10-07.

## Contexto

O reconhecimento automático não encontra tudo: nome em minúscula, apelido que identifica por
contexto, lugar descrito em vez de nomeado. A política de dado pessoal admite a falha, e faltava
instrumento — sem medida, "o detector não encontra tudo" é frase que ninguém consegue melhorar.

## Decisão

**Quem anota reporta o dado pessoal que encontrar, e quem tem função de auditoria aprova.**

A tela permite marcar o trecho e justificar. Nada é alterado por esse ato: o relato entra numa fila,
e só quem tem a função decide se é dado pessoal.

Confirmado, **o trecho é substituído no item reportado, e a correção entra na cadeia de custódia
como evento**. O original cifrado permanece intacto; o que estava em claro deixa de estar.

**Cada confirmação é registrada como caso.** Periodicamente, os casos acumulados são revistos: o que
se repete vira melhoria do reconhecimento — nova regra, ajuste de configuração, outro recurso do
modelo.

**A correção em massa acontece por reprocessamento**, depois que o reconhecimento melhora, e não
por busca do trecho reportado: busca exata alcança o nome repetido, mas não o lugar descrito de três
maneiras. O reprocessamento alcança os dois.

Isso cobre tudo que é anotado — quem anota já está lendo, e o custo do relato é marginal.

## Recusados

**Amostragem periódica como instrumento principal.** Inspeciona pouco e diz pouco: um achado em cem
itens devolve taxa real entre zero e cinco por cento, o que não decide nada. E deixa fora tudo o
que não foi sorteado.

**Correção automática em massa a partir do relato.** Resolveria o caso do nome repetido e falharia
no caso que mais escapa, dando sensação de cobertura que não existe.

**Alterar o item no momento do relato, sem auditoria.** Quem anota erraria para mais, e um falso
positivo vira apagamento de conteúdo legítimo sem ninguém revisar.

## Consequências

O número de relatos é um **piso**, não uma taxa: diz que pelo menos tantos escaparam, não que foram
só esses. Afirmar taxa exigiria amostragem, que fica para quando houver necessidade de afirmar.

Entre o relato confirmado e o reprocessamento, o mesmo dado pode continuar em claro em outros itens.
É exposição aceita em troca de não correr correção em massa sobre busca que não alcança o caso
difícil — e é razão para o reprocessamento não ser adiado indefinidamente.

**Reprocessar muda texto de itens já anotados.** Se o trecho corrigido era relevante para a
classificação, a anotação pode não valer mais, e isso precisa ser verificado antes de reprocessar um
acervo com anotação feita.

## O que reabre

Se for preciso afirmar a taxa de resíduo — numa publicação, ou diante de questionamento —, entra
amostragem com precisão declarada, e o histórico de relatos serve para calibrar o tamanho.
