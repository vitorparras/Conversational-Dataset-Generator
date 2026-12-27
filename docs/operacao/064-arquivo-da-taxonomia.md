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

O sistema confere isso nos dois sentidos, procurando o exemplo inteiro, sem diferenciar maiúsculas
nem espaços; trecho alterado ou cortado não é encontrado:

- **Versão nova sobre material que já existe.** A partida procura cada exemplo nos textos do
  domínio, inclusive os de lote em revisão, e recusa a versão que tem um deles. A busca custa cerca
  de 15 ms por item, e a partida espera por ela. A versão em uso não é conferida de novo.
- **Material novo sobre versão em vigor.** O material entra, e o exemplo que aparece nele deixa de
  ser mostrado nas telas e em `GET /taxonomy`. Para trocá-lo, suba uma versão nova.

Quatro casos ficam fora: a versão gravada antes de essa conferência existir; o material que outro
processo grava entre a conferência da partida e a gravação da versão; o item cuja chave foi
declarada perdida, que não abre e não impede a partida; e o texto que a reexecução da sanitização
regrava, que não é comparado de novo com os exemplos.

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
- **changes:** a única chave opcional: o que mudou nas categorias desde as versões gravadas
  antes desta, como diz a seção seguinte.

Todo `label` é obrigatório e não fica em branco; `"label": null` conta como rótulo que falta. A tela
mostra o rótulo, e a anotação grava o identificador. O rótulo não se repete entre os valores de um
mesmo eixo nem entre os motivos, porque quem anota não saberia qual das duas opções escolhe: rótulos
que só diferem em maiúsculas ou em espaço nas pontas contam como repetidos.

Versão e identificadores são de letras minúsculas, algarismos, `.`, `_` e `-`, começam por letra ou
algarismo e têm até 64 caracteres. Os identificadores não se repetem dentro da sua lista.

## Subir uma versão nova com anotação já feita

A partida compara cada versão nova com as já gravadas do domínio. Categoria nova e `label` diferente
passam. Se o domínio já tem anotação, a categoria que sumiu desde a última versão, ou cuja
`definition`, `includes` ou `excludes` mudou, precisa estar em `changes`, com o `id` e o tipo da
mudança:

```json
"changes": [
  {"category": "categoria-a", "kind": "redefinida"},
  {"category": "categoria-b", "kind": "removida"}
]
```

| `kind` | Quando usar | Vale para |
|---|---|---|
| `esclarecida` | O texto mudou, o sentido não | categoria que está no arquivo |
| `redefinida` | A categoria passa a cobrir outra coisa | categoria que está no arquivo |
| `removida` | A categoria deixou de existir | categoria que saiu do arquivo |
| `dividida` | O que ela cobria foi repartido | as duas situações |

O texto de cada categoria é comparado com o da última versão que a teve. Por isso a categoria
removida que volta com outro texto também precisa ser declarada, e a que volta com o mesmo texto,
não. Da comparação até a versão ficar gravada, nenhuma anotação entra nas versões comparadas.

A partida confere se a mudança foi declarada e se o tipo cabe, e não julga se o tipo escolhido é o
justo. As anotações anteriores ficam como estão, na versão em que foram feitas. Cada mudança
declarada vira um evento da cadeia de custódia, com o tipo e o `id` da categoria, nunca o texto. Na
versão seguinte, troque `changes` pelas mudanças dela, ou tire a chave. Sem anotação no domínio,
nada precisa ser declarado. Sem versão anterior, ou com a última sem resumo e o domínio sem
anotação, não há com o que comparar: o que `changes` trouxer é gravado sem conferência.

O banco guarda, com cada versão, o arquivo inteiro como a partida o leu
([0099](../decisoes/0099-o-banco-guarda-o-arquivo-da-taxonomia.md)) e um resumo SHA-256 do texto de
cada categoria, que serve para comparar. O que foi escrito no arquivo não sai mais do banco nem das
cópias, e o exemplo retirado das telas continua lá: não escreva nele nada que precise ser apagado.

A versão gravada antes de o banco guardar o arquivo ou os resumos recebe o que falta na primeira
partida com o próprio arquivo dela, e só com ele. Antes de trocar o arquivo, suba uma vez com o
atual. Com a cadeia de custódia quebrada, essa partida é recusada até a cadeia ser verificada.

Só `definition`, `includes` e `excludes` são comparados. Mudança em `parent`, `key`, eixo, valor ou
motivo não é cobrada. Três mudanças de categoria também passam, e quem mantém o arquivo precisa
conferi-las:

- **Versão antiga que ficou sem resumo.** Se ela não é a última, não entra na comparação. A
  categoria que só existiu nela conta como nova quando volta, mesmo com outro texto, e a
  partida recusa declará-la em `changes`. Se o sentido mudou, dê a ela outro `id`.
- **Versão gravada antes da primeira anotação.** Ela não é comparada de novo. Se o domínio volta ao
  arquivo anterior e é anotado nele, a versão já gravada sobe depois sem cobrar o que mudou entre as
  duas, e as seguintes também não cobram.
- **Duas partidas ao mesmo tempo com arquivos diferentes.** A versão que a outra grava durante a
  espera é comparada, mas ainda pode receber a primeira anotação antes de esta terminar.

## Voltar a uma versão já gravada

O material que entra é comparado só com os exemplos da versão em uso. Por isso, a versão que volta
a valer depois de outra, seja uma antiga ou a última gravada, é conferida na partida se entrou
material desde a última conferência dela. A categoria que já teve o exemplo retirado não entra na
conferência, porque não aparece em tela nenhuma.

A partida registra na cadeia, como do sistema, a versão que voltou e o último item do domínio
naquele momento. A conferência leva cerca de 15 ms por item do domínio, pela medida da #1411, de
quando cada leitura entrava sozinha na cadeia; hoje entram juntas, até 500 itens por vez.
Partir de novo com a versão em uso não confere nada, e o domínio que nunca trocou de versão não
paga esse tempo. O material que outro processo do núcleo grava durante a partida não é visto.

## Versão guardada sem o texto

Versão gravada antes de o banco guardar o arquivo fica sem o texto até uma partida carregar o
arquivo dela. A exportação de campanha feita nessa versão é recusada, porque o texto acompanha o
conjunto. Ponha de volta na pasta o arquivo daquela versão, sem mudar nada nele, e reinicie: a
partida confere o resumo e completa a linha. Depois de exportar, volte o arquivo em uso e reinicie
de novo. Com campanha aberta em outra versão, a partida recusa a troca: espere a campanha encerrar.

## O que a partida recusa

A partida para, e a recusa nomeia o domínio, o arquivo e o defeito, quando:

- o arquivo falta, não pode ser lido, começa com a marca de ordem de bytes (BOM), não é JSON ou
  repete uma chave;
- há chave desconhecida, chave ausente ou valor de outro tipo, nomeado pelo caminho, como
  `$.categories[2].colour`;
- qualquer regra da seção anterior é quebrada. O rótulo que falta é nomeado pelo identificador de
  quem o perdeu, como `eixo 'eixo-a' sem rótulo`. O repetido é nomeado com o identificador da
  segunda opção, como `rótulo de valor do eixo 'eixo-a' repetido: 'ROTULO_VALOR_1', em 'valor-2'`;
- falta em `changes` uma mudança, o tipo não cabe, ou a categoria declarada não mudou: a recusa traz
  todas as categorias de uma vez, com os tipos que servem;
- o domínio tem anotação, o arquivo é de versão nova e a última gravada ainda não tem o resumo das
  categorias: a recusa diz a versão gravada. Suba uma vez com o arquivo dela, e depois com o novo;
- o domínio tem campanha aberta em outra versão: a recusa diz qual. Volte o arquivo anterior e só
  suba o novo depois de encerrar a campanha;
- um exemplo de versão nova, ou de versão que volta a valer, aparece no material: a recusa diz a
  categoria, e nunca o exemplo nem o item. Escreva outro no arquivo, com versão nova;
- os exemplos precisam ser conferidos e a chave mestra não pôde ser lida, ou algum item não abriu. A
  recusa diz quantos itens foram. Item com texto retido, à espera da reexecução da sanitização,
  conta como não aberto: volte o arquivo anterior, reexecute e só então suba o novo;
- a versão volta a valer e a cadeia de custódia não aceita o registro da volta.

Com um domínio recusado, nenhum sobe. A partida que carrega diz, por domínio, a versão, o arquivo e
o resumo, e a rota `GET /taxonomy` ([060](060-configuracao-do-nucleo.md)) devolve o que carregou,
sem os exemplos retirados. Domínio criado com o núcleo no ar fica sem taxonomia até a partida
seguinte.

## Arquivo anterior aos rótulos

Até a #1396, valores e motivos eram textos soltos, e o eixo não tinha `label`. A partida recusa esse
formato pelo caminho, como `$.axes[0].values[0]`. Para atualizar, escreva os rótulos, mantenha os
identificadores e declare versão nova em `version`. A versão já gravada continua como está, e as
anotações feitas com ela também. Dela o banco tem só os identificadores: como o arquivo já não é
lido, o texto dele não entra, e a exportação de campanha feita nela é recusada. Se o domínio já tem
anotação, leia antes o limite descrito na
[060](060-configuracao-do-nucleo.md).
