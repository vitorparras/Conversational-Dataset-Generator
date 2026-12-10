# Como contribuir

Obrigado pelo interesse. As regras de qualquer contribuição estão no [AGENTS.md](AGENTS.md).

## Antes de escrever

Dúvida, defeito ou ideia começam por uma issue, no formulário de cada um. Além de correção
trivial, **espere o alinhamento na issue antes de escrever**: trabalho descartado desmotiva mais
que espera. Vulnerabilidade ou exposição de dado vai pelo [SECURITY.md](SECURITY.md), nunca em issue.

## Na sua máquina

Como subir o projeto: [README](README_PT-BR.md); a árvore e os comandos: [020](docs/operacao/020-codigo-no-repositorio.md).
Antes de enviar, rode da raiz:

```
python tools/dev/check.py
```

É o portão do pull request na sua máquina: os mesmos passos, na mesma ordem, lidos da lista que a
verificação contínua usa. Build, testes e formato rodam só nos projetos que a mudança alcança, um
de cada vez. O que pesa demais para cada push (banco, serviço de linguagem, ferramentas fixadas,
suítes inteiras) aparece como "na CI", com o motivo, e o navegador roda só lá. Depois vêm a
documentação e o título dos commits. Não há build remoto antes do push: em seguida, só a CI do PR.

Texto segue as [regras de escrita](docs/regras-de-escrita.md); código, as [regras de código](docs/regras-de-codigo.md).

## Commits e branches

Branch `<tipo>/<slug>`, com o mesmo tipo do commit (`feat`, `fix`, `docs`, `chore`, `ci`, `test`,
`build`, `refactor`); slug curto, minúsculas, hífens, sem acento; issue única vai na frente, como em
feat/37-comando-unico. [Conventional Commits](https://www.conventionalcommits.org) no commit:
`tipo(escopo): descrição`, imperativo, minúscula, sem ponto final, até 72 caracteres. Um assunto
por commit; corpo só quando acrescenta o que o título não diz.

## O pull request

Um pull request resolve uma issue e segue o modelo que o GitHub abre. Toda mudança, inclusive de
quem mantém, passa por pull request com a verificação verde; a aprovação e o merge são do dono.

## Ferramentas de IA

Pode usar. Quem abre o pull request responde por ele: revisou cada linha, entende o que ela faz e
a testou. Nenhuma linha de atribuição a ferramenta ou agente de IA no commit nem no pull request.

## Se você discorda de uma decisão

Discordar é bem-vindo: abra uma issue apontando a decisão de `docs/decisoes/` e diga qual condição
de revisão dela se realizou, ou que argumento faltou. **Não contorne decisão vigente em silêncio:**
substitua-a por outra decisão, ou siga-a.

## Dado pessoal

**Nenhum dado pessoal, segredo ou caminho de máquina em arquivo algum**, nem em exemplo ou teste.
Use identificadores sintéticos, nunca nomes plausíveis: um nome inventado pode coincidir com pessoa
real, e neste domínio a coincidência tem consequência.

## Licença

O código é AGPL-3.0-or-later: contribuições entram sob a mesma licença. Material e datasets não
acompanham o repositório e têm regime próprio, descrito em `docs/privacidade/`.
