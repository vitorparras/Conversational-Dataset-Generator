# 0069 — AGPL-3.0 ou versão posterior, com uma grafia só

> Decisão vigente. 2026-12-10. Substitui a [0009](0009-licenca-do-software-e-dos-dados.md) quanto à
> versão da licença do software.

## Contexto

A [0009](0009-licenca-do-software-e-dos-dados.md) licencia o software sob AGPL-3.0 sem dizer se
vale só a versão 3 ou também as posteriores. Cada arquivo respondeu de um jeito: o `CITATION.cff`
declarava `AGPL-3.0-or-later`, o `language-service/pyproject.toml` declarava `AGPL-3.0-only`, e o
README, o CONTRIBUTING e as regras do Semgrep, a forma antiga `AGPL-3.0`, que o SPDX não recomenda
por ser ambígua. Quem procurasse a licença acharia três.

## Decisão

**O software é licenciado sob a AGPL-3.0 ou, a critério de quem recebe, qualquer versão posterior
publicada pela Free Software Foundation.** Toda declaração da licença do repositório usa a grafia
SPDX `AGPL-3.0-or-later`, e nenhuma outra. O `REUSE.toml` da raiz a declara para todos os arquivos,
no lugar de cabeçalho em cada um. O inventário das licenças de terceiros que o pacote leva fica em
`THIRD-PARTY-NOTICES.md`, gerado dos locks por `tools/dev/third_party.py`.

O resto da 0009 continua vigente: material e datasets não acompanham o software.

## Alternativas recusadas

**`AGPL-3.0-only`.** O GOVERNANCE não prevê termo de cessão: cada contribuição fica de quem a
escreveu. Para adotar uma versão futura, o projeto precisaria do consentimento de cada pessoa que
já contribuiu, e uma só que não respondesse prenderia o código na versão 3.

**Manter `AGPL-3.0` sem sufixo.** É a grafia que o SPDX descontinuou justamente por não dizer qual
das duas vale.

**Cabeçalho de licença em cada arquivo.** Repete a mesma linha em centenas de arquivos, e o
`.editorconfig` já desliga a regra que o exigiria.

## Consequências

Uma versão futura da AGPL fica disponível a quem recebe sem que o projeto peça nada a ninguém. Em
troca, o projeto confia à FSF a redação dessas versões: quem recebe pode escolher uma posterior que
o projeto não leu.

Mudar a grafia em qualquer lugar passa a ser divergência desta decisão.

## O que reabre esta decisão

Se a FSF publicar uma versão da AGPL que deixe de exigir a publicação das alterações de quem
oferece o sistema pela rede, a versão posterior contraria a razão da 0009, e as versões seguintes
do projeto passam a `AGPL-3.0-only`.

As condições que reabrem a 0009 continuam valendo.
