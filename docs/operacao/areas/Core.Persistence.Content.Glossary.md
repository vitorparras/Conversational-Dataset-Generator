# Glossário do domínio

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Glossary`
- Piso: 90 %
- Crítica: sim
- Fase: 7
- Partes da mutação: 10
- Motivo: Guarda as entradas e as dúvidas do glossário, seladas e só de inclusão, e recusa a entrada
  cujo exemplo aparece inteiro no material do domínio; cada leitura dessa busca é um evento da
  cadeia antes de o texto ser aberto (requisito 019); separada de
  `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Glossary.Tests`
