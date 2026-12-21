# 0089 — Em formulário longo, a ação principal pode ficar depois da primeira dobra

> Decisão vigente. 2026-12-21. Substitui a 0058 quanto à primeira dobra em formulário longo.

## Contexto

A [0058](0058-padrao-de-usabilidade-e-visual.md) pede que, a 1366x768, a tela caiba na primeira
dobra, com a ação principal visível. Em cinco formulários a ação vem depois do último campo e fica
abaixo de 768 px; as medidas estão na [022](../arquitetura/022-revisao-manual-de-acessibilidade.md).

## Decisão

**Em formulário cujos campos não cabem na primeira dobra a 1366x768, a ação principal pode ficar
depois dela, com rolagem.**

A ação curta de decidir, como Autorizar e Recusar na reversão, continua na primeira dobra.
A ação fixa no rodapé da janela, como na campanha e na anotação, continua permitida, e não é
exigida. O resto da 0058 continua valendo, também nesses formulários.

## Alternativas recusadas

- **Ação antes dos campos:** a pessoa a encontraria antes de preencher, fora da ordem de leitura.
- **Exigir a ação fixa no rodapé da janela em todo formulário longo:** mudaria os cinco formulários
  medidos, e a barra ocupa parte da altura da janela durante todo o preenchimento.
- **Dividir o formulário em etapas:** traria mais telas e um estado a guardar entre elas.

## Consequências

Formulário longo deixa de ser reprovado só pela posição da ação. **Piora:** sem a ação fixa no
rodapé, quem o abre não a vê sem rolar, e quem revisa precisa julgar se a tela é formulário longo ou
decisão curta.

## O que reabre esta decisão

Um roteiro de usabilidade em que a pessoa não ache a ação, ou deixe o formulário sem enviar, por
ela estar depois da dobra.
