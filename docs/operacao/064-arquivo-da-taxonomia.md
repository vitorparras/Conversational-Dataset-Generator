# 064 — O arquivo da taxonomia de cada domínio

> Operacional. 2026-12-14.

A taxonomia de cada domínio é configuração, num arquivo carregado na partida
([decisão 0004](../decisoes/0004-taxonomia-configuravel.md)). Um domínio do banco sem arquivo
válido não sobe, e nenhum outro sobe com ele ([requisito 008](../requisitos/008-rotulo-dentro-da-taxonomia.md)).

## Onde fica

A chave `Taxonomy:Folder` ([060](060-configuracao-do-nucleo.md)) leva uma pasta, e nela há um
arquivo por domínio, chamado `<nome do domínio>.json`: o domínio `dominio-a` lê o arquivo com
esse nome. A tela não altera essa chave nem os arquivos. Criar domínio
([027](027-criar-dominio.md)) pede o arquivo dele antes.

## Exemplo

```json
{
  "version": "dominio-a-1",
  "categories": [
    {"id": "categoria-a", "label": "ROTULO_A", "definition": "DEFINICAO_A",
     "includes": ["EXEMPLO_INCLUI_1"], "excludes": ["EXEMPLO_EXCLUI_1"], "parent": null, "key": "1"},
    {"id": "categoria-a1", "label": "ROTULO_A1", "definition": "DEFINICAO_A1",
     "includes": [], "excludes": [], "parent": "categoria-a", "key": "2"}
  ],
  "axes": [{"id": "eixo-a", "values": ["valor-1", "valor-2"]}],
  "undecided_reasons": ["contexto-insuficiente"]
}
```

**Exemplo sem trecho de material real.** Nenhum exemplo de `includes` ou `excludes`, neste
documento, no arquivo de uma instalação ou num teste, copia trecho de conversa do acervo: o arquivo
sai da custódia, vai para o repositório e para a tela. Exemplos são escritos para o arquivo.

## O que o arquivo tem

- **version:** o nome da versão. A primeira carga de uma versão fica gravada com o resumo SHA-256
  do arquivo, e não muda mais. Arquivo mudado declara versão nova: a mesma versão com outro
  conteúdo recusa a partida.
- **categories:** a lista, na ordem em que a tela mostra. Cada categoria tem `id`, `label`,
  `definition`, `includes`, `excludes`, `parent` e `key`, todos presentes.
- **parent:** `null`, ou o `id` de uma categoria declarada antes. Subcategoria é a categoria com
  pai.
- **key:** a tecla que escolhe a categoria, um caractere. Não se repete no arquivo e não é uma das
  reservadas pela tela: `[`, `]`, `e`, `g` e `c`.
- **axes:** os eixos de dimensão, cada um com `id` e a lista fechada `values`. A lista de eixos
  pode ser vazia, e o domínio fica sem dimensão; um eixo sem valores é recusado, e não há valor
  por padrão.
- **undecided_reasons:** a lista fechada dos motivos de não decidir, com pelo menos um.

Identificadores, versão, valores e motivos são de letras minúsculas, algarismos, `.`, `_` e `-`,
começam por letra ou algarismo e têm até 64 caracteres. Não se repetem dentro da sua lista.

## O que a partida recusa

A partida para, e a recusa nomeia o domínio, o arquivo e o defeito, quando:

- o arquivo falta, não pode ser lido, começa com a marca de ordem de bytes (BOM), não é JSON ou
  repete uma chave;
- há chave desconhecida, chave ausente ou valor de outro tipo, nomeado pelo caminho, como
  `$.categories[2].colour`;
- qualquer regra da seção anterior é quebrada.

Com um domínio recusado, nenhum sobe. A partida que carrega diz, por domínio, a versão, o arquivo e
o resumo, e a rota `GET /taxonomy` ([060](060-configuracao-do-nucleo.md)) devolve o que carregou.
Domínio criado com o núcleo no ar fica sem taxonomia até a partida seguinte.
