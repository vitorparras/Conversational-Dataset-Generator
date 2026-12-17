# Reversão da pseudonimização

> Operacional. 2026-12-16.

- Projeto/pacote: `Core.Persistence.Content.Reversal`
- Piso: 90 %
- Crítica: sim
- Fase: 5
- Partes da mutação: 3
- Motivo: Guarda o pedido de reversão, a autorização e a revelação, e só abre o mapa do item depois
  de a cadeia gravar quem viu (requisitos 007 e 019); a recusa também é evento; separada de
  `Core.Persistence.Content` para que cada mutante rode só os testes dela, dentro do teto da 017.
  Projeto de teste próprio: `Core.Persistence.Content.Reversal.Tests`.
  Com 3 partes, levaram de 5,5 a 13,4 min (run 50116939949)
