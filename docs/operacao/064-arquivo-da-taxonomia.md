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
  "axes": [
    {"id": "eixo-a", "label": "ROTULO_EIXO_A",
     "values": [{"id": "valor-1", "label": "ROTULO_VALOR_1"}, {"id": "valor-2", "label": "ROTULO_VALOR_2"}]}
  ],
  "undecided_reasons": [{"id": "contexto-insuficiente", "label": "ROTULO_MOTIVO"}]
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
- **axes:** os eixos de dimensão, cada um com `id`, `label` e a lista fechada `values`, em que cada
  valor tem `id` e `label`. A lista de eixos pode ser vazia, e o domínio fica sem dimensão; um eixo
  sem valores é recusado, e não há valor por padrão.
- **undecided_reasons:** a lista fechada dos motivos de não decidir, com pelo menos um, cada um com
  `id` e `label`.

Todo `label` é obrigatório e não fica em branco; `"label": null` conta como rótulo que falta. A tela
mostra o rótulo, e a anotação grava o identificador. O rótulo não se repete entre os valores de um
mesmo eixo nem entre os motivos, porque quem anota não saberia qual das duas opções escolhe: rótulos
que só diferem em maiúsculas ou em espaço nas pontas contam como repetidos.

Versão e identificadores são de letras minúsculas, algarismos, `.`, `_` e `-`, começam por letra ou
algarismo e têm até 64 caracteres. Os identificadores não se repetem dentro da sua lista.

## O que a partida recusa

A partida para, e a recusa nomeia o domínio, o arquivo e o defeito, quando:

- o arquivo falta, não pode ser lido, começa com a marca de ordem de bytes (BOM), não é JSON ou
  repete uma chave;
- há chave desconhecida, chave ausente ou valor de outro tipo, nomeado pelo caminho, como
  `$.categories[2].colour`;
- qualquer regra da seção anterior é quebrada. O rótulo que falta é nomeado pelo identificador de
  quem o perdeu, como `eixo 'eixo-a' sem rótulo`. O repetido é nomeado com o identificador da
  segunda opção, como `rótulo de valor do eixo 'eixo-a' repetido: 'ROTULO_VALOR_1', em 'valor-2'`.

Com um domínio recusado, nenhum sobe. A partida que carrega diz, por domínio, a versão, o arquivo e
o resumo, e a rota `GET /taxonomy` ([060](060-configuracao-do-nucleo.md)) devolve o que carregou.
Domínio criado com o núcleo no ar fica sem taxonomia até a partida seguinte.

## Arquivo anterior aos rótulos

Até a #1396, valores e motivos eram textos soltos, e o eixo não tinha `label`. A partida recusa esse
formato pelo caminho, como `$.axes[0].values[0]`. Para atualizar, escreva os rótulos, mantenha os
identificadores e declare versão nova em `version`. A versão já gravada continua como está, e as
anotações feitas com ela também: o banco guarda só identificadores, e nunca guardou rótulo.
