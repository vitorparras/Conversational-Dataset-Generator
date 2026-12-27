# 010 — Validação

> Descrição. 2026-12-27.

O que já se mediu da qualidade da ferramenta, o que cada dado prova e o que ninguém validou. Esta
página não mede nada: cada número vem do registro que ela cita.

## O corpus de referência

A pasta [corpus](corpus/) traz três conversas sintéticas no formato de entrada
([cdg-conversa/1](../operacao/036-formato-cdg-conversa-1.md)), que se enviam como qualquer
material, e `docs/pesquisa/corpus/esperado.json` dá o destino que a
[política 001](../privacidade/001-dado-pessoal.md) e a [002](../privacidade/002-o-que-se-preserva.md)
mandam dar a cada um dos 37 trechos: 16 a pseudonimizar, com o mesmo referente na conversa, 7 a
remover e 14 a preservar. Nome é identificador (`NOME_A`), nunca nome plausível, e documento,
contato e senha são literais impossíveis: com ele se confere a forma e o referente, não o
reconhecimento de nome.

## O que o dado prova

**Correferência.** O Stanza udcoref, medido pelo [053](../operacao/053-medicao-da-correferencia.md)
em 20 conversas sintéticas, ficou abaixo do limiar de 0,95 na precisão geral e na das mensagens que
misturam línguas ([registro](../historico/005-medicao-da-correferencia.md)), e não entrou. A pior
conta foi a ligação de uma menção ao nome do autor: o modelo acertou 0,243 das ligações que fez, e
das que devia fazer achou 0,794.
Por isso a [0060](../decisoes/0060-correferencia-na-resposta-da-fronteira.md) liga a menção ao
autor pela regra por nome, e o apelido de um autor recebe marcador próprio, distinto do dele. A
medição conta essa ligação à parte (`test_measurement_reports_the_link_to_authors_apart`), e a
regra está em `MentionLinkedToAnAuthorGetsTheAuthorMarker` e `NicknameOfAnAuthorGetsItsOwnMarker`.

O dado vale para um modelo que não foi treinado em pt, numa máquina, num dia. Não diz quanto
acertaria um modelo treinado em pt, nem quanto acerta a regra por nome.

**Conferência de nome no texto livre.** O que a curadoria escreve passa pelo `FreeTextCheck`, que
pede confirmação quando o serviço acha nome ou quando há identificador. O conjunto
`core/tests/fixtures/free-text/measured-names.json` tem 84 textos sintéticos e a resposta do
`pt_core_news_md@3.8.0` a cada um.

| Texto | Pede confirmação | Resultado |
|---|---|---|
| Sigla inventada, sem nome | 7 de 12 | 7 barrados à toa |
| Gíria, sem nome | 7 de 12 | 7 barrados à toa |
| Código, sem nome | 5 de 12 | 5 barrados à toa |
| Nome inventado em maiúscula | 18 de 24 | 6 passam |
| Nome inventado em minúscula | 18 de 24 | 6 passam |

Nenhum ajuste medido melhora os dois lados: cada um troca um erro pelo outro.

| Regra | Barrados à toa, de 36 | Nomes que passam, de 48 |
|---|---|---|
| Como está | 19 | 12 |
| Perguntar também com iniciais maiúsculas | 28 | 6 |
| Perguntar também em minúsculas | 22 | 9 |
| Perguntar também como frase, com maiúscula e ponto | 24 | 6 |
| Contar só o que o modelo lê como nome próprio | 9 | 30 |

Perguntar também como frase é uma troca, não uma piora: corta pela metade os nomes que passam, de 12
para 6, ao custo de 5 confirmações a mais em 36 textos sem nome. A regra fica como está porque o
pedido de confirmação já aparece em 19 dos 36, e todo ajuste que acha mais nome o faz aparecer mais.

Barrar à toa custa uma confirmação, e nada se perde. Nome que passa não gera aviso: "zqx nav 7" é
barrado e "texto zqx nav" passa. Por isso a conferência ajuda quem escreve e não garante texto sem
nome.

`FreeTextCheckMeasureTests` refaz as contas da regra com as respostas gravadas, sem o
serviço; `language-service/tests/unit/test_spacy_recognizer.py` confere as respostas com o modelo
instalado e refaz as contas dos ajustes. Trocado o modelo, grava-se a resposta nova e refaz-se a
conta. Nome inventado não diz quanto a conferência acerta com nome real.

## O que não foi validado

- **Reconhecimento de nome.** O serviço acha pessoa, lugar e organização pelo spaCy pt, e a medição
  dele ([003](../historico/003-medicao-do-modelo.md)) é de disco, memória e tempo, não de acerto.
  Quantos nomes reais ele acha em pt-BR ninguém mediu; a medida acima usa só nome inventado.
- **A regra por nome.** Os testes fixam o comportamento caso a caso; a regra não foi medida contra
  o corpus ouro da correferência, e a ferramenta da medição só carrega o Stanza
  (`language-service/tools/measure_coreference.py`, linha 29).
- **Senha e segredo.** Nenhum reconhecedor os acha, e o contrato não tem tipo para eles
  (`OccurrenceKinds`): o reconhecedor do serviço devolve só pessoa, lugar e organização
  (`language-service/src/language_service/recognizers/spacy_recognizer.py`, linhas 13 a 15).
- **Endereço.** A remoção pela forma (`IdentifierStep`) alcança documento, conta, placa, aparelho,
  telefone e endereço eletrônico, não o endereço de rua que a política 001 manda remover.
- **Singularização e citação longa.** Nenhum detector as alcança; é lacuna declarada da
  [política 002](../privacidade/002-o-que-se-preserva.md), e só a revisão humana do lote as vê.
- **Material real.** Nada foi medido em conversa real.

## Resultado por versão

Nenhuma versão foi publicada, e nenhuma rodou o corpus. O resultado de cada uma entra aqui quando
ela existir.

Ver [regras de escrita](../regras-de-escrita.md).
