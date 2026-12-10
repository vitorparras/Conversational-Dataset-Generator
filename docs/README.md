# Documentação

> Descrição. Por onde cada público começa, e o mapa das pastas; o conteúdo de cada uma está no
> README dela.

**Esta pasta é a fonte da verdade do projeto.** O que o sistema deve garantir, o que foi decidido e
por quê, e como ele funciona vive aqui. As tarefas para chegar nisso vivem nas issues.

## Por onde começar

| Quem | Comece por |
|---|---|
| Cura o acervo: recebe, revisa, anota, arbitra | [protocolo de anotação](pesquisa/001-protocolo-de-anotacao.md), [divergência](pesquisa/002-resolucao-de-divergencia.md), [os três destinos de cada trecho](privacidade/001-dado-pessoal.md), [o que se preserva](privacidade/002-o-que-se-preserva.md), [mapa de telas](arquitetura/013-mapa-de-telas.md) |
| Opera uma instalação: sobe, configura, guarda a chave, responde por ela | [PRIVACY.md](../PRIVACY.md), [SECURITY.md](../SECURITY.md), [subir o núcleo publicado](operacao/021-subir-o-nucleo-publicado.md), [configuração](operacao/060-configuracao-do-nucleo.md), [abrir o envio](operacao/057-abrir-o-envio-numa-instalacao-nova.md), [guarda da chave](operacao/002-guarda-da-chave.md), [backup](operacao/005-backup.md), [verificação da custódia](operacao/007-verificacao-da-custodia.md), [vazamento](operacao/008-incidente-vazamento.md) |
| Desenvolve: muda código ou documento | [CONTRIBUTING.md](../CONTRIBUTING.md), [GOVERNANCE.md](../GOVERNANCE.md), [visão geral](arquitetura/001-visao-geral.md), [código no repositório](operacao/020-codigo-no-repositorio.md), [verificação local e CI](operacao/059-verificacao-local-e-ci.md), [decisões](decisoes/README.md) |

## Pastas

| Pasta | O que vive lá |
|---|---|
| [`requisitos/`](requisitos/) | O que o sistema garante, e por quê |
| [`decisoes/`](decisoes/) | O que foi decidido, as alternativas recusadas e o que reabre cada decisão |
| [`arquitetura/`](arquitetura/) | Como o sistema é construído |
| [`privacidade/`](privacidade/) | Tratamento de dado pessoal, custódia e acesso |
| [`operacao/`](operacao/) | Como rodar, implantar, salvar e verificar |
| [`pesquisa/`](pesquisa/) | Metodologia, métricas, protocolo de anotação, bibliografia |
| [`roadmap/`](roadmap/) | A ordem em que as garantias entram, e o que cada inversão custaria |
| [`historico/`](historico/) | Registro do que já aconteceu. **Autoridade zero** |

Antes de escrever qualquer documento, leia [regras de escrita](regras-de-escrita.md); antes de
escrever código, [regras de código](regras-de-codigo.md).

## Quando duas fontes discordam

1. Decisão vigente em `decisoes/`
2. Requisito em `requisitos/` e política em `privacidade/`
3. `roadmap/` — vincula **só na ordem**: nunca no que o sistema garante. Ordem que exija
   contrariar os dois níveis acima é erro do roadmap, não deles
4. Issues
5. `arquitetura/`, `operacao/`, `pesquisa/` — descrevem, não mandam
6. `historico/` — nunca manda

A lista ordena pastas, não resolve empate dentro do nível 1. **Duas decisões vigentes que se
contradigam são defeito, não hierarquia a interpretar**: uma delas tem de ser substituída, pelo que
o [README das decisões](decisoes/README.md) já manda — arquivo novo, nunca edição do antigo. Até
que isso aconteça, nenhuma das duas está resolvida por ser mais recente.

**Numa decisão vigente pode-se trocar o alvo de um link** cuja rota ou arquivo apontado saiu, sem
mudar uma palavra da norma; o PR diz que foi só troca de link. Qualquer outra edição da norma
continua exigindo decisão nova.

**Divergência não se resolve sozinha.** Abra uma issue de divergência citando os dois arquivos.
