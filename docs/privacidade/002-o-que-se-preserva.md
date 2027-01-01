# 002 — O que se preserva de propósito

> Norma vigente. 2026-10-04.

Anonimizar é fácil de exagerar, e o exagero não dá sinal de erro: o pipeline termina, o relatório
diz que nada identificável restou, e o que sobrou não serve para anotar. Acervo ilegível é dataset
sem valor, e a [decisão 0001](../decisoes/0001-as-duas-contribuicoes.md) trata o dataset como
contribuição, não subproduto. Quem anota decide intenção, papel e gravidade, e as três se leem no
contexto — removê-lo é destruir o produto para proteger quem o texto já não identifica.

## Fica

O **conteúdo do que foi dito**, inclusive o ilícito, o violento e o ofensivo. É o objeto. Acervo que
suaviza o que foi dito mede a suavização, não o fenômeno.

O **registro linguístico**: gíria, código de grupo, erro de grafia, abreviação, emoji, caixa alta,
pontuação repetida, mistura de línguas. A variação é o que se estuda em português brasileiro, nada
disso identifica, e normalizar qualquer um deles apaga sinal.

A **estrutura temporal**: a ordem das mensagens e o intervalo entre elas. Silêncio de três dias e
resposta em dez segundos querem dizer coisas diferentes. No texto,
ficam "ontem", o dia da semana, a hora e o ano sozinho.

O **papel e o vínculo**, pseudonimizados: que `PESSOA_1` manda e `PESSOA_2` executa é o achado;
quem são elas, não. O mesmo vale para o lugar: bairro e cidade viram `LUGAR_1` (0056).

A **quantidade**: valor, volume, unidade, moeda. Número não identifica quando não é documento nem
contato, e é frequentemente o que a anotação classifica.

A **referência geográfica genérica** — tipo de lugar. O endereço exato, não.

## Sai, mesmo parecendo contexto

A combinação que singulariza um evento. Data exata, local exato e papel, juntos no mesmo trecho,
identificam mesmo com todos os nomes substituídos; quando os três coexistem, generaliza-se o local.

A data escrita no texto, inclusive o mês e ano curtos, como "3/24" e "mar 24", que vira `[data]`
([0101](../decisoes/0101-data-escrita-vira-marcador.md)).

A citação literal e longa de documento, que costuma trazer identificador no meio do texto corrido e
escapa do detector justamente por não parecer nome.

## A linha, em uma frase

**Preserva-se o que descreve o fato; retira-se o que aponta a pessoa.** Quando os dois estão no
mesmo valor, generaliza-se até deixar de apontar, em vez de apagar.

## Quem impõe

A aplicação, no mesmo passo em que atribui destino a cada trecho — ver
[dado pessoal](001-dado-pessoal.md). Nem tudo o que sai, porém, tem detector. Credencial, segredo e
parte do endereço postal o sistema não tira sozinho
([0126](../decisoes/0126-o-que-a-sanitizacao-tira-sozinha.md)). Singularização por data, local e
papel juntos, e citação longa de documento, são julgamento, e só a revisão humana do lote as
alcança. É lacuna declarada, não garantia automática.

## O que esta política aceita

Texto pseudonimizado **não é texto anônimo**. Quem conhece o caso reconhece o caso, e nenhuma
sanitização consegue o contrário sem destruir o material. Daí a consequência: o acervo
pseudonimizado continua sob custódia e sob controle de acesso, e é a exportação — não a sanitização
— que decide o que pode sair.

Data e hora absolutas de cada mensagem ficam no acervo, porque a cronologia é parte do que está sob
custódia. O que sai leva as datas deslocadas por uma mesma quantidade em cada acervo, que preserva
os intervalos e perde a ancoragem ([0020](../decisoes/0020-exportacao-desloca-datas.md)). A
quantidade é sorteada uma vez, na partida do servidor, e sem ela guardada o acervo não é exportado.
