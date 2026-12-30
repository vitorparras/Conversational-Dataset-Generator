# 060 — Configuração do núcleo

> Operacional. 2026-12-10.

O que cada chave de configuração do núcleo pede, aceita e recusa, e o que as rotas sem tela
respondem. O comando que sobe o núcleo em desenvolvimento está no [README](../../README_PT-BR.md); o
banco e o serviço de linguagem de desenvolvimento, em
[061](061-banco-e-servico-em-desenvolvimento.md).

A partida pede o banco de desenvolvimento ([061](061-banco-e-servico-em-desenvolvimento.md))
de pé e o esquema já aplicado pelo `migrate` ([016](016-migracao-do-esquema.md)).
No comando do README, a senha do papel `app` é a `DATABASE_APP_PASSWORD` que o banco recebeu,
lida pelo `read`, que não a mostra, e chega ao núcleo pela `CDG_DATABASE__PASSWORD`.

No Git Bash, o `MSYS_NO_PATHCONV=1` impede que o `-subj /CN=localhost` vire caminho do Windows;
como ele desliga a conversão de todos os argumentos, o `openssl` roda dentro de `$KEYS`, com nomes
relativos. Nos outros shells a variável não tem efeito.

`Tls:CertificateFile` e `Tls:KeyFile` são obrigatórias ao servir, sem valor padrão, e levam os
caminhos do certificado e da chave privada, ambos em PEM e a chave sem senha. O núcleo só escuta em
`https://`, também no loopback: não há porta em claro, e um pedido em claro não recebe conteúdo. Um
`Host:Urls` com `http://` recusa a configuração. A partida recusa, nomeando o que viu, arquivo
ausente, PEM ilegível, certificado e chave que não formam par, certificado vencido ou ainda não
válido, e a chave com permissão aberta a quem não é o dono ou dentro da pasta do executável. O
certificado autoassinado serve à instalação local. O `migrate` não os exige. Resposta traz
`Strict-Transport-Security` (suposição, ver [0046](../decisoes/0046-material-do-canal-cifrado.md)).
A instalação não usa proxy: o núcleo atende direto e não lê cabeçalho de encaminhamento, e a origem
de um pedido é o endereço da conexão ([0048](../decisoes/0048-retardo-da-entrada.md)).

`Installation:Kind` é obrigatória, sem valor padrão, e só aceita `real` ou `demonstracao`, escritos
assim. A demonstração roda sem cópia de guarda da chave e sem recuperação testada, e diz isso no
nome da instalação (`(DEMONSTRAÇÃO)`), na tela `/estado-do-sistema`, no detalhe de `/status` (só com
sessão de Administração técnica ou Auditoria; sem sessão, só `alive` e `ready`) e numa linha de
aviso na partida.
A instalação real também declara `Custody:LastRecoveryTest` (data ISO) e `Custody:Holder`, e sem os
dois, ou com um valor de exemplo em algum deles, a partida recusa nomeando a chave: o do
`.env.example` e o marcador de quem detém a cópia em
[024](024-arquivos-de-custodia-da-chave.md), em qualquer caixa e com espaços nas pontas. Valor
vazio é recusado em qualquer instalação, também numa chave opcional.

`Passwords:WorkFactor` é obrigatória ao servir, sem valor padrão, e leva o fator de trabalho da
derivação das senhas, um número inteiro de iterações que quem instala escolhe: de 600000 a 10000000
na instalação real e de 1 a 10000000 na demonstração
([0047](../decisoes/0047-fator-de-trabalho-das-senhas.md)). `ITERACOES` no comando do README é
marcador. A recusa nomeia a chave e o limite; a tela `/configuracao` mostra o valor em vigor e de
onde veio.

`Passwords:ResetLinkLifetime` é obrigatória ao servir, sem valor padrão, e leva o prazo do link de
reposição de senha, uma duração maior que zero de no máximo `1.00:00:00`, escrita como as da sessão
([0079](../decisoes/0079-reposicao-por-link.md)). Faltando ou fora disso, a partida recusa e a nomeia.

`Passwords:ResetLinkAddress` é obrigatória ao servir, sem valor padrão, e leva o endereço público
que o link de reposição abre, absoluto em `https`, sem usuário, consulta nem fragmento, como
`https://cdg.example`. O link nunca sai do endereço que a requisição traz, porque é ele que dá a
entrada à pessoa. Faltando ou fora disso, a partida recusa e a nomeia.

`Session:IdleTimeout` e `Session:AbsoluteTimeout` são obrigatórias ao servir, sem valor padrão, e
levam cada uma uma duração maior que zero (`00:30:00`, horas:minutos:segundos, ou `1.00:00:00`, com
dias), de no máximo `01:00:00` a primeira e `1.00:00:00` a segunda, os tetos do nível AAL2 da
[NIST SP 800-63B-4](https://doi.org/10.6028/NIST.SP.800-63b-4) (2025); acima deles a partida e a
tela `/configuracao` recusam. A primeira conta o tempo sem atividade e cada pedido a renova; a
segunda conta desde a entrada e nada a renova. Faltando uma, a partida recusa e a nomeia.
A sessão vive só na memória do núcleo: reiniciar encerra todas. `POST /session` entra (`name` e
`password`) e entrega o cookie
`__Host-sessao`, com Secure, HttpOnly e SameSite=Strict; `DELETE /session` encerra; `GET /session`
confere. Pedido sem sessão viva recebe 401 com `signIn`, a rota da entrada; levar a pessoa até lá
sem perder o que submeteu espera a interface.

`Grants:MaximumDays` e `Grants:NoticeLead` são obrigatórias ao servir, sem valor padrão, e
levam cada uma um número inteiro de dias, de 1 a 3650. A primeira é o prazo mais longo de uma
concessão feita na tela `/concessoes`: o último dia concedido vai no máximo até hoje mais esses
dias.
A segunda é a antecedência com que uma concessão vigente aparece como "Vence em breve" e com
que o núcleo, uma vez por dia, avisa quem a concedeu; a concessão feita pelo comando avisa a
curadoria do domínio. Faltando uma, a partida recusa e a nomeia; a migração não as pede.

`Annotation:DraftLifetime` é obrigatória ao servir, sem valor padrão: por quanto tempo o rascunho de
uma anotação dura depois da última mudança, em dias.horas:minutos:segundos, maior que zero e de no
máximo 30 dias. Vencido, o rascunho não volta mais à tela, e o núcleo o apaga na partida e a cada
hora. O exemplo do repositório usa 7 dias; a migração não pede a chave.

Nas rotas JSON, toda recusa é um problema (tipo application/problem+json, escopo na issue #1116),
inclusive o 400 de um corpo que não se lê e o 413 de um corpo que não anuncia o tamanho: o motivo
vem em `detail`, e o que a rota diz além vai em extensão com nome próprio, como `signIn`. Nenhum
problema leva o traceId, que muda a cada pedido e distinguiria recusas que se leem iguais. Três
respostas ficam sem corpo:

- a 404 de quem não alcança a rota, igual à de uma rota que não existe; um método que a rota não
  aceita também cai nela, e o núcleo não responde 405;
- o 500 de uma falha não prevista, que não diz nada da falha;
- o 403 de um pedido que o navegador diz vir de outro site, antes de qualquer rota.

As rotas, as respostas e os corpos estão em
[rotas-json.openapi.json](../arquitetura/rotas-json.openapi.json); nenhuma rota do núcleo serve
essa descrição.

`Audit:ServerLogDirectory` é obrigatória ao servir, sem valor padrão, e leva o caminho absoluto da
pasta onde o servidor de banco escreve o registro `csv` (o `/var/log/postgresql` da imagem de
`tools/database`). A partida recusa pasta ausente, sem arquivo `.csv` ou ilegível ao processo, e o
`migrate` não a exige. O núcleo só lê essa pasta. `GET /audit/server?from=...&to=...` (instantes
com fuso, como `2026-11-01T12:00:00Z`, `from` antes de `to` e no máximo 7 dias) lista, de uma sessão
viva, o que o servidor registrou no intervalo: hora, papel, banco, classe, comando e objeto, nunca o
texto do comando; mais de 10000 linhas, ou um intervalo maior, é 400 com o que se aceita em
`detail`. Só a
sessão de quem tem a função Auditoria lê a rota. A tela `/auditoria/servidor` mostra as mesmas
linhas, cada uma comparada com a cadeia.

O servidor de banco precisa registrar `log_statement = mod`, `log_timezone = UTC` e
`pgaudit.log_relation = on` (a imagem de `tools/database` já faz), e a partida recusa o que falta:
sem o último a linha de auditoria não diz a tabela, e sem os outros o comando recusado, o DDL e o
`TRUNCATE`, não ficam em camada nenhuma, ou o registro não é lido.

`audit-compare` compara esse registro com a cadeia de custódia, sem servir nada:
`nucleo audit-compare --Audit:From=... --Audit:To=... --Audit:ServerLogDirectory=... --Database:...`
(a credencial é a da aplicação). Para cada papel, tabela e comando, confere quantas vezes o
servidor viu o que a cadeia registrou, pelo mapa de `AuditMap` (passo da cadeia ↔ tabela e
comando), e imprime cada diferença com os passos envolvidos. Sai com 0 quando não há diferença
nova e com 20 quando há; uma diferença marcada como conhecida sai com o motivo e não reprova.
Nas tabelas de texto, de mapa e de origem, não pede evento a leitura cujo comando é, letra por
letra, uma consulta do núcleo que não devolve nem compara o texto; o resumo do texto cifrado não
conta como leitura dele (`TextFreeReads`). Comando que não é consulta do núcleo, ou que o servidor
não escreveu inteiro, conta sempre como leitura de texto. A dispensa vale para qualquer papel do
banco, e o que essas consultas devolvem é identificador, contagem, resumo do cifrado e chave
embrulhada.

`Audit:CompareInterval` é obrigatória ao servir, sem valor padrão, e leva a duração (de `00:01:00`
a `49.00:00:00`, como `01:00:00`) entre duas comparações, feitas pelo próprio núcleo sobre o que
passou desde a anterior, com um minuto de folga para o registro alcançar. Diferença nova vira aviso
no log do núcleo (papel, tabela, comandos, contagens e passos, nunca um comando ou valor), e
`GET /status`, com sessão de Administração técnica ou Auditoria, traz em `auditComparison` o
resultado da última (`Pending`, `Agreed`, `Different` ou `Failed`), quando terminou e quantas
diferenças novas e conhecidas achou; sem sessão, só `alive` e `ready`. O `migrate` não a exige.

`Ingestion:Conditions` é obrigatória ao servir, sem valor padrão, e leva as condições de origem que
a instalação reconhece, separadas por vírgula, da mais restrita para a mais permissiva (`restrita`
no comando do README é exemplo): a posição na lista é a ordem de restrição. Lista vazia, nome
repetido ou que não seja de letras minúsculas, algarismos e sublinhado recusam a partida; o
`migrate` não a exige. Lote aberto sem condição declarada recebe a primeira da lista, e
a tela `/configuracao` mostra a lista em vigor, de onde veio, com a mais restrita marcada.

`Ingestion:ReviewSampleSize` é opcional, sem valor padrão, e leva quantos itens a revisão de um
lote sorteia no máximo ([requisito 035](../requisitos/035-revisao-do-lote-por-amostra.md)): um
inteiro a partir de 1, senão recusa a partida. Sem ela, a tela da revisão recusa o sorteio; o lote
com menos itens que o tamanho tem todos na amostra.

`Metrics:SmallSliceLimits` é obrigatória ao servir, sem valor padrão, e leva o limite do recorte
pequeno de cada domínio, em pares `nome=limite` separados por vírgula (`dominio-a=10,dominio-b=5`
no comando do README é exemplo), com o limite inteiro de 1 em diante. Na tela `/andamento`, as
contagens seguem a [0080](../decisoes/0080-supressao-complementar-do-recorte-pequeno.md). Nome repetido, par sem `=`
ou limite fora disso recusam a partida, e domínio do banco sem par também, nomeado na recusa.
Domínio criado com o núcleo no ar fica com a tela indisponível até a partida seguinte, que já exige
o par dele. O `migrate` não a exige.

`Metrics:ReliableBases` é opcional e leva, nos mesmos pares, a quantos itens um resultado da
concordância passa a ser confiável em cada domínio ([0032](../decisoes/0032-representacao-na-dupla-anotacao.md)).
Domínio sem par usa 30. Abaixo disso o resultado aparece com a marca "Base pequena". Par fora da
forma recusa a partida.

`Export:MinimumItems`, `Export:MinimumPerCategory` e `Export:LargestRatio` são opcionais, sem valor
padrão, e levam, nos mesmos pares, os limites de suficiência de cada domínio: o mínimo de itens do
conjunto, o mínimo de itens de cada categoria e quantas vezes a maior categoria pode ter os itens da
menor. Domínio sem os três não exporta: a recusa diz qual falta, e nenhum valor é presumido. Par
fora da forma recusa a partida.

`Export:LegalBasis` é opcional e leva a base legal do tratamento, que a ficha de todo conjunto
exportado imprime ([065](065-formato-cdg-dataset-1.md)). É uma só para a instalação. Sem ela, a ficha
traz "estudos por órgão de pesquisa (LGPD art. 7º, IV, e art. 11, II, c)". Quem não é órgão de
pesquisa precisa declarar a sua. O valor é uma linha de até 200 caracteres, com letras, números,
espaço e `, . ; ( ) / - §`, sem endereço de página. Outro caractere recusa a partida. Não ponha nome
de instituição nem de pessoa: o texto sai no conjunto, e a ferramenta não reconhece um nome ali.

`Taxonomy:Folder` é obrigatória ao servir, sem valor padrão, e leva o caminho absoluto da pasta
com o arquivo da taxonomia de cada domínio ([064](064-arquivo-da-taxonomia.md)). Caminho relativo
recusa a partida, e domínio do banco sem arquivo válido também, com nenhum domínio no ar. Domínio
criado com o núcleo no ar fica sem taxonomia até a partida seguinte. O `migrate` não a exige, e
criar domínio ([027](027-criar-dominio.md)) sim. `GET /taxonomy`, com sessão de uma das quatro
funções que têm domínio, devolve a taxonomia do domínio da sessão como a partida a carregou:
domínio, arquivo, resumo, versão, categorias, eixos e motivos, com identificador e rótulo em cada
categoria, eixo, valor de eixo e motivo, e as mudanças declaradas; sem taxonomia carregada, 404.

Num domínio com anotação, a versão nova da taxonomia só sobe com as mudanças das categorias
declaradas no arquivo ([064](064-arquivo-da-taxonomia.md)). Se a última versão gravada ainda não tem
o resumo das categorias, a partida pede subir uma vez com o arquivo dela. **Limite:** o arquivo
anterior à #1396, sem rótulo em eixo, valor ou motivo, já não é lido, e com os rótulos ele deixa de
ser o mesmo arquivo. O domínio que tem anotação e cuja última versão gravada é de um arquivo assim
não sobe versão nova, e nenhum arquivo resolve: a saída exige decisão de quem mantém a ferramenta.

`Ingestion:MaxBytes` é opcional e vale 10485760 (10 MiB): o maior arquivo, em bytes, que uma
submissão aceita. Um arquivo maior é registrado como rejeitado (413) sem ser lido além do limite;
o valor tem de ser inteiro, de 1 a 16777216 (16 MiB), senão recusa a partida. O serviço de
linguagem recusa pedido acima de 16 Mi caracteres somados os textos e corpo acima de 208 MiB,
antes de lê-lo quando o tamanho vem declarado.

`Replication:MinLength` e `Replication:MinSenders` são opcionais e valem 20 e 2: o critério do
conteúdo replicado, o mesmo para todo domínio. Um texto vira replicado (é marcado, sem sair do
conjunto) quando tem ao menos `MinLength` pontos de código (de 1 a 100000) e foi enviado por ao
menos `MinSenders` remetentes distintos (de 2 a 1000); valor fora disso recusa a partida.
A tela `/configuracao` mostra os dois valores em vigor, com a origem.

`Custody:VerificationInterval` é obrigatória ao servir, sem valor padrão, e leva uma duração maior
que zero, no mesmo formato dos prazos da sessão (`00:05:00`, ou `1.00:00:00`, com dias); o `migrate`
não a exige. Faltando ela, ou levando outra coisa, a partida recusa e a nomeia. O núcleo verifica a
cadeia de custódia assim que sobe e depois uma vez a cada intervalo, uma de cada vez. Não é checagem
de partida: cadeia quebrada não impede a subida, nem muda o `ready`, nem tira a leitura; o veredito
vai ao registro do núcleo, como erro, com a sequência do primeiro evento inconsistente e a
informação de ter ficado registrado ou não. Verificação que não chega ao fim (banco fora, por
exemplo) também vai ao registro, com o tipo da falha, e a próxima sai no intervalo seguinte.
`GET /custody/verification`, de uma sessão viva, devolve a última verificação que a cadeia registrou
(instante, se passou, quantos eventos leu e, se falhou, a sequência do primeiro inconsistente; nada
do conteúdo dos eventos), o intervalo em vigor e `overdue`, verdadeiro quando não há nenhuma
registrada ou quando a última é mais velha que duas vezes o intervalo: "nunca rodou" e "parou de
rodar" não se confundem com "passou". Sem nenhuma registrada, `last` vem nulo. O intervalo também
aparece na tela `/configuracao`.

`Custody:SealSituation` é obrigatória ao servir, sem valor padrão, e declara onde a instalação
guarda o selo da cadeia: `External`, `Internal` ou `Manual`; o `migrate` não a exige. As duas
primeiras exigem `Custody:SealDestination`, um endereço `https`; a manual não tem destino e o
recusa. O núcleo não vê o destino, e a recusa pega só o que a configuração deixa reconhecer como sob
o mesmo controle da base: esquema que não é `https`, caminho de arquivo, `localhost` ou loopback, o
nome ou o endereço da própria máquina, o mesmo servidor do banco e endereço com usuário (que não
aparece na mensagem); a recusa diz qual regra pegou. Qualquer outro destino é declaração da
instalação. `Custody:InstallationId`, também obrigatória ao servir, é o UUID que os selos da
instalação levam; gere um, uma vez, e mantenha o mesmo ao restaurar ou trocar de máquina
([030](030-selo-manual.md)). `POST /custody/verification`, de uma sessão viva, recebe
`{"seal": "<texto do selo>"}` (a forma `CDG-SELO-2|...`, ou a antiga, `CDG-SELO-1|...`), verifica a
cadeia e a compara com o selo: devolve se os elos fecharam, como a cadeia está contra o selo
(`Holds`, `CountBelowSealed`, contagem menor que a selada, `DigestDiffers`, resumo diferente,
`OtherInstallation`, selo de outra instalação, ou `NotAuthentic`, código que a chave mestra daqui
não dá) e o que essa verificação protege na situação declarada, nunca integridade sem qualificar.
Texto que não é um selo recebe 400 com o motivo em `detail` e o caso em `problem`, sem verificar
nada. Selo desta instalação, com
código que confere, que a cadeia não sustenta grava a verificação como falha, com o motivo, e a
escrita fica bloqueada até a restauração de uma cópia ([009](009-incidente-cadeia-quebrada.md));
selo de outra instalação, não autêntico, sem identificador ou de antes da restauração registrada
só avisa. O `GET /custody/verification`
traz a situação, o mesmo texto e a data do último selo registrado (`lastSeal`, nula quando não há
nenhum). Na situação `Manual`, quem opera emite e confirma o selo pela tela Custódia, em Selo
([030](030-selo-manual.md)). No `POST /custody/verification` e na confirmação da tela, corpo acima
de 1 KiB recebe 413 sem ser lido (um problema na rota; na tela, sem corpo). A verificação traz
`warning` quando não há selo ou o último tem mais de 7 dias, e o `/status` traz só esse aviso
(`sealWarning`), sem a data nem o selo, e só com sessão de Administração técnica ou Auditoria; sem
sessão, só `alive` e `ready`.

No `External` e no `Internal`, o núcleo envia o selo ao destino uma vez por dia, por `https` com a
validação padrão do certificado, sem seguir redirecionamento e com 30 s de limite, e só depois do
envio grava o evento `SealRecorded`, que aponta o selo que foi enviado, ainda que a cadeia tenha
crescido entre o envio e a gravação. Se o envio falha (rede, certificado, resposta que não seja 2xx
ou tempo esgotado), nada é gravado, o log diz o motivo e a contagem do selo, nunca o selo, e a
próxima tentativa vem no intervalo seguinte. Ao subir, o núcleo espera o que resta do dia desde o
último selo registrado. Uma produção de exportação envia um selo na hora, sem esperar o intervalo, e
não segue se o envio falhar. A situação `Manual` não envia nada.

Se o servidor de banco cai enquanto grava, o arquivo `csv` que ele escrevia fica terminado numa
linha cortada, sem a quebra de linha, e o servidor segue em outro arquivo. Essa última linha de um
arquivo que já não é o mais recente não vira entrada nem erro: a leitura a deixa de fora e nomeia o
arquivo, em `cutOffFiles` na resposta de `GET /audit/server`, em uma linha `aviso:` do
`audit-compare`, em `auditComparison.cutOffFiles` de `GET /status` (só com sessão de Administração
técnica ou Auditoria; sem sessão, só `alive` e `ready`) e em um aviso no log do núcleo.
Na resposta de `GET /audit/server` e no `audit-compare`, o nome aparece enquanto o arquivo estiver
na janela lida. No `/status`, os nomes ficam até o núcleo reiniciar, cada um uma vez só, na ordem em
que foram vistos, e uma rodada que falha não os apaga; a lista vive só na memória do processo e
volta vazia quando o núcleo sobe de novo. O log tem um aviso por arquivo, na rodada que o lê pela
primeira vez. É só um aviso, e o código de saída do `audit-compare` não muda por causa dele. Não se
mexe no arquivo: o núcleo nunca o escreve, renomeia nem remove, e o que se queira fazer com ele é
decisão de quem opera o servidor. Uma linha ilegível no meio de um
arquivo continua sendo erro, e a última linha do arquivo mais recente, que o servidor ainda pode
estar escrevendo, é lida inteira na leitura seguinte, sem aviso.

`MasterKey:File`, `MasterKey:LabelsFile` e `MasterKey:EpochsFile` são obrigatórias ao servir, sem
valor padrão, e levam os caminhos dos arquivos da chave, dos rótulos e das épocas, nunca a chave. O
núcleo recusa arquivo ausente, com permissão aberta a quem não é o dono do processo, dentro da
pasta do executável, ou fora do formato, e a recusa não mostra o conteúdo. O `migrate` não os
exige. Detalhes em [024](024-arquivos-de-custodia-da-chave.md).

O núcleo inicia o serviço de linguagem e só abre a porta depois que ele responde. A chave
`LanguageService:Executable` é opcional e serve só ao desenvolvimento: vale apenas com
`DOTNET_ENVIRONMENT=Development`, e fora desse ambiente a chave, se escrita, recusa a partida e é
nomeada na recusa; nenhuma configuração dispensa a conferência da pasta. A chave é o interpretador
do ambiente virtual de `language-service/`, em caminho absoluto, porque `dotnet run` roda a partir
da pasta do projeto; o `$(...)` do comando do README o obtém, e o `uv run --frozen` já cria ou
completa o ambiente a partir de `uv.lock`, com o modelo de português do spaCy. Com a chave, em
Development, o núcleo usa esse executável e não confere a pasta (o registro de inicialização diz que
ela não foi conferida). Sem a chave, usa o interpretador da pasta `language-service/` dentro da
pasta do executável (uma pasta irmã não vale) e, antes de iniciar, confere cada arquivo contra o
`SHA256SUMS`; manifesto ausente, vazio ou ilegível, arquivo ausente ou soma divergente recusa a
partida e nomeia o arquivo (o manifesto, pelo caminho absoluto). O núcleo inicia o interpretador em
modo isolado (`-I`): `PYTHONHOME` e `PYTHONPATH` herdados do ambiente não alcançam o serviço. Os
testes do núcleo usam o mesmo comando para achar o interpretador.
`LanguageService:AnalyzeTimeoutSeconds` (padrão 10, de 1 a 3600 segundos) limita cada análise:
vencido o prazo, o desfecho é serviço indisponível, nunca lista vazia; valor fora desse intervalo
recusa a configuração.

`Recognizer:Kind` escolhe o reconhecedor, e só aceita `http` (padrão) ou `fake`, escritos assim.
Com `http`, o núcleo pergunta ao serviço de linguagem. Com `fake`, não inicia o serviço e decide
pelo próprio texto: cada `ZQX-FAKE-PERSON` vira uma ocorrência; `ZQX-FAKE-NOTHING` dá análise sem
ocorrência; qualquer outro texto fica sem análise, como serviço inalcançável. Com `fake`, a chave
`LanguageService:Executable` e a pasta `language-service/` são dispensáveis. Os testes do núcleo
sobem o host com `fake`; o ensaio contra o serviço real tem `Category=RealService` e é saltado
com aviso quando o `uv` não resolve o ambiente do serviço.

`Suggestion:Kind` escolhe o mecanismo de sugestão da anotação, e só aceita `none` (padrão) ou
`exercise`, escritos assim. Com `none`, o formulário não sugere nada e todo rótulo é criado pela
pessoa. Com `exercise`, sugere a primeira categoria da taxonomia em vigor como única e principal,
na versão `exercicio-1`: um mecanismo de exercício, deliberadamente simples. Trocar o valor não
reescreve anotação gravada ([008](../arquitetura/008-modulo-anotacao.md)).

A chave opcional `Host:LogFile` grava o registro também no arquivo que ela nomeia, em caminho
absoluto ou relativo à pasta do executável, com as linhas e a redação do console. Sem ela, o
registro vai só ao console; com ela, um arquivo que não abre para escrita impede a inicialização.
Se a escrita no arquivo falhar depois, por disco cheio, o núcleo avisa uma vez na saída de erro e
segue registrando só no console.

SIGTERM ou CTRL+C encerra o núcleo: ele conclui as requisições em curso, encerra o serviço de
linguagem, fecha o registro e sai com código 0. Uma conferência de inicialização que falha sai com
69, e a configuração recusada, com 78. Uma falha que o encerra ao abrir a porta ou ao servir, como a
porta já ocupada, sai com 70 (salvo memória esgotada ou corrompida, que o processo não relata) e a
saída de erro nomeia o tipo da falha, nunca a mensagem.

Com o núcleo de pé, `https://127.0.0.1:5080/status` responde, sem sessão, só `alive` e `ready`.
Com sessão de Administração técnica ou Auditoria, responde o detalhe: `alive`, `ready`,
`recognizer`, `languageService`, `restartAttempt`, `checkedAt` e `checks[]`, com o reconhecedor em
vigor, o estado atual do serviço de linguagem, a tentativa de religá-lo que está em curso, quando as
conferências terminaram e o resultado de cada conferência de inicialização; com sessão de outro
papel, a mesma 404 da rota inexistente. O resultado de cada conferência também sai no log da
partida, uma linha por conferência, com o nome e o resultado.

Se o processo do serviço termina, `languageService` passa a `Unavailable` e `ready` a falso, e o
verbete e a decisão de critério não são gravados até ele voltar. O núcleo o religa sozinho, em até
três tentativas: a primeira 10 s depois da queda, a segunda 1 min depois de a primeira falhar e a
terceira 5 min depois da segunda. Ele para na primeira que dá certo. Durante a tentativa,
`languageService` é `Restarting`, `restartAttempt` traz o número dela, nulo fora disso, e a tela
`/estado-do-sistema` mostra "Religando, tentativa 2 de 3". A tela não muda sozinha: o link
"Atualizar" busca de novo a situação, as conferências e as versões, sem recarregar a página. Quando
o serviço volta, "O que aconteceu" diz a hora da queda, a da volta e a tentativa. O resultado de
cada tentativa, com o número, sai no registro e entra na cadeia de custódia. A tentativa
interrompida pelo encerramento do núcleo não terminou e não entra na cadeia. Uma queda nova continua
a contagem de onde ela parou; depois de uma hora com o serviço de pé, as três tentativas recomeçam.
Com o núcleo encerrando, nada é religado.

Esgotadas as três, o registro diz que o serviço não será mais religado, a tela pede para reiniciar o
núcleo, e o serviço fica indisponível até isso ser feito. A saída é encerrar o núcleo e iniciá-lo de
novo, como na [023](023-iniciar-o-nucleo-publicado.md); o encerramento dela apaga `/tmp/senha-app`, que se grava
outra vez, como na [021](021-subir-o-nucleo-publicado.md), antes de iniciar. A partida sobe o
serviço de novo, e todos voltam a entrar. Com `fake`, nenhum serviço é vigiado:
`languageService` é `null`, e `ready` depende só das conferências.
A tela `/estado-do-sistema` mostra, em Versões, a versão do núcleo, o commit de que ele foi
construído e, quando a árvore tinha mudança não registrada, que há alterações fora do commit;
versão que o núcleo não obteve aparece como "Não obtida", nunca vazia. As versões do serviço de
linguagem, do contrato do serviço e do modelo são as que o serviço de linguagem informa em
`/version`, lidas a cada consulta sem guardar a anterior, e cada uma fica "Não obtida" por conta
própria quando o serviço não a informa (campo vazio ou só com espaços conta como ausente).
Com `fake` (sem conexão), com o serviço indisponível, recusando o segredo, fora do tempo ou
respondendo algo que não é versão, as três ficam "Não obtida". O contrato que o serviço informa
pode diferir do que o núcleo fala nas requisições; a tela mostra o do serviço. A do esquema do
banco é a versão que a conferência de inicialização confirmou no banco, fixada na partida e não
relida a cada consulta. A mesma lista sai no registro, na linha
`Versões em execução`, com o esquema já preenchido e as três do serviço lidas uma vez, depois que
o serviço tem porta e segredo, sem esperar além do limite de leitura; ausentes aparecem como
`<absent>`.

`POST /analysis` recebe `text` e `language` e analisa o texto pelo reconhecedor em vigor. Análise
concluída responde 200 com `reference`, `occurrences`, `kinds` (contagem por tipo, escrito como o
reconhecedor o escreve) e `modelVersion`. Sem análise, responde 503 com a causa em `detail`, mais
`reference` e `reason`, e nada é gravado. Retomar é pedir de novo com `resumes` igual à `reference`
da recusa, e o registro liga as duas pela referência; `resumes` que não seja um GUID recusa com 400.
Campo desconhecido, ou `text` e `language` ausentes ou nulos, recusam o pedido com 400. `language`
aceita qualquer texto: o núcleo o repassa, e o reconhecedor da Fase 1 o ignora. Como subir e
conferir o núcleo publicado sem cliente HTTP: [021](021-subir-o-nucleo-publicado.md),
[023](023-iniciar-o-nucleo-publicado.md) e [022](022-conferir-o-nucleo-publicado.md).

Publicado para um alvo, o núcleo é um executável único, com a plataforma de execução dentro dele, e
só o `core/src/Core.Host/appsettings.json` ao lado; o `.github/workflows/package.yml`, disparado à
mão, guarda os dois como artefatos do workflow. O mesmo, para `linux-x64`, a partir da raiz:

```
dotnet restore core/src/Core.Host/Core.Host.csproj --locked-mode -p:RuntimeIdentifier=linux-x64
dotnet publish core/src/Core.Host/Core.Host.csproj --no-restore --configuration Release \
  -p:ContinuousIntegrationBuild=true --runtime linux-x64 --output publish/linux-x64
```

O executável grava o alvo para o qual foi publicado e, posto num destino de outra arquitetura,
como `win-x64` sob emulação num Windows ARM, recusa subir com o código 69, nomeando o alvo e o
destino. Tamanho e tempo de subida medidos estão em
[002](../historico/002-medidas-do-artefato.md).

As chaves `Database:Host`, `Database:Name` e `Database:Username` e a senha são obrigatórias para
servir: o núcleo confere as garantias do banco com o papel `app` antes do serviço de linguagem e
recusa iniciar, com o código 78, se faltar alguma, nomeando as que faltam. A porta vai junto, em
`Database:Host` (`servidor:5432`). A senha vem de exatamente uma de duas chaves:
`CDG_DATABASE__PASSWORD` (a caixa não importa), com a senha, ou `Database:PasswordFile`, com o
caminho de um arquivo de até 4096 caracteres que a contém, do qual o núcleo descarta a quebra de
linha final. Com as duas, ou com arquivo ausente, ilegível, vazio ou maior, recusa com o mesmo
código, nomeando `Database:PasswordFile` e sem mostrar a senha nem o valor da chave, que é sensível
como ela. O arquivo mantém a senha fora do ambiente do processo, e é por ele que o compose da raiz
a entrega.

A conexão com o banco é sempre cifrada, e o certificado do servidor tem de valer para o nome ou
endereço de `Database:Host` e vir de uma autoridade confiável. `Database:RootCertificateFile`,
opcional, leva o caminho do PEM dessa autoridade; sem ela, vale a confiança do sistema. Arquivo
ausente ou sem certificado recusa a configuração, e um servidor sem TLS ou com certificado que não
se verifica faz a partida recusar. O `$TLSDB` do comando do README é a pasta da autoridade local de
[061](061-banco-e-servico-em-desenvolvimento.md).
