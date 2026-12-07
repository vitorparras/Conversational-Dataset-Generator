# Reconhecedor com spaCy

> Norma vigente. 2026-12-07. Um PR, teto padrão de 400 linhas ([0054](../../../decisoes/0054-teto-por-fatia-e-migracao-por-data.md)).

O serviço de linguagem troca o reconhecedor vazio da fase 1 pelo modelo pt_core_news_md, que o
grupo padrão de `language-service/pyproject.toml` já instala. Não há chave, opção nem recuo para o
vazio: o serviço sobe com o modelo ou não sobe ([requisito 022](../../../requisitos/022-operacao-sem-servico-externo.md)).

**Rótulos.** O NER do modelo dá `PER`, `LOC`, `ORG` e `MISC`. `PER` vira `PERSON`, `LOC` vira
`LOCATION` e `ORG` vira `ORGANIZATION`. `MISC` (obra, evento, gentílico) não vai: a lista
fechada de tipos
(`language-service/src/language_service/recognizers/occurrence_kind.py`) não tem tipo para ele,
e um tipo inventado seria recusado pelo núcleo ([0063](../../../decisoes/0063-tipo-separa-pessoa-de-lugar.md)). Um teste confere que o modelo
instalado tem esses quatro rótulos e nenhum outro, para que um modelo novo com rótulo a mais
reprove o build em vez de perder ocorrência calado.

**Deslocamentos.** O início e o fim da entidade no spaCy (start_char e end_char) são índices
de cadeia Python, ou seja, pontos de código, a unidade da fronteira; vão sem conversão. Classe
gramatical e função sintática são a classe e a dependência (pos_ e dep_) do núcleo sintático da
entidade, como pede a
[0018](../../../decisoes/0018-contrato-da-fronteira.md). O teste monta um `Doc` com palavras
sintéticas, um caractere fora do plano básico antes da entidade e as três etiquetas, sem carregar
modelo, e confere tipo e posições.

**Versão do modelo.** Lida uma vez, na carga, do `meta` do modelo: língua, nome e versão, na
forma `pt_core_news_md-3.8.0`, o nome do pacote e a versão dele.

**Carga e subida.** O modelo carrega depois de lidos a porta e o segredo e antes de abrir a porta:
a linha que anuncia a porta passa a dizer também que o modelo está pronto. Pela
[medição](../../../historico/003-medicao-do-modelo.md), `import spacy` e `spacy.load` levam cerca de
2 s, até uns 4 s em máquina ocupada; o núcleo espera 30 s por padrão
(`LanguageService:StartupTimeoutSeconds`), que basta e não muda. O modelo carrega sem o
lematizador e as regras de atributos, que o reconhecedor não lê; um teste confere que entidades,
classes e funções ficam iguais às do modelo inteiro. O ganho é pequeno, cerca de 0,1 s na carga.
A carga entra no tempo da subida sem rede (`tools/verify-code/steps/offline_start.py`), cujo
limite passou de 5 s para 7 s: com o reconhecedor vazio a subida levava 4,0 s, e a carga do
modelo soma cerca de 1,1 s sob strace.

**Memória.** Pela mesma medição, o processo do serviço com `md` fica em cerca de 390 MiB depois de
analisar (332 MiB só carregado); os 900 MB da issue são do `lg`. A [011](../../../operacao/011-servico-de-linguagem.md)
diz que a máquina reserva isso além do núcleo. Na CI, cada teste que sobe o serviço real paga essa
memória e a carga; o pico medido vai no PR.

**Modelo ausente.** `spacy.load` que falha (modelo ausente, quebrado ou de outra versão do spaCy)
sai com código 4 e uma linha em português na saída de
erro, antes de anunciar a porta. O núcleo já trata isso: a conferência da partida recusa com "o
serviço encerrou com código 4 antes de responder"
(`core/src/Core.Host/Supervision/LanguageServiceStartupCheck.cs`).

**Concorrência.** A rota síncrona roda em várias threads, e o spaCy não promete análise simultânea
segura num mesmo objeto; o reconhecedor serializa as análises com uma trava. O spaCy recusa
texto acima de 1.000.000 de caracteres (max_length, E088), o que hoje daria 500; não ocorre
porque o leitor limita cada texto a 64 KiB, mas o leitor de documento terá de respeitar esse teto.

**O que sai.** O reconhecedor vazio deixa o código de produção; os testes usam o dublê que já
existe. O idioma do pedido segue ignorado, como na fase 1: o modelo é um só.
