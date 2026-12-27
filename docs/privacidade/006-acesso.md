# 006 — Acesso a material sensível

> Norma vigente. 2026-10-04.

Ninguém alcança nada por omissão. Pessoa cadastrada e sem concessão explícita vê lista vazia, não
tela de erro — tela de erro informa que existe material atrás dela. A concessão é por domínio e por
função, nunca global: quem anota num domínio não alcança outro.

| Função | O que alcança |
|---|---|
| Anotação | Texto pseudonimizado dos domínios concedidos; grava anotação |
| Arbitragem | O mesmo, mais as anotações divergentes do item e a resolução |
| Curadoria do acervo | O mesmo, mais texto bruto e sanitizado do próprio domínio, contagens da campanha, ingestão, aprovação de lote e exportação, que uma pessoa pede e outra aprova |
| Avaliação | Contagens, métricas e estado de campanha. **Nenhum conteúdo** |
| Auditoria | Registro de eventos e de acesso. **Nenhum conteúdo** |
| Administração técnica | Operação do sistema. **Nenhum conteúdo** |

**Avaliação e auditoria não se confundem:** a auditoria alcança quem fez o quê, a avaliação alcança
o que o trabalho produziu. Sem a de avaliação, mostrar o andamento exigiria conceder acesso ao texto
([requisito 029](../requisitos/029-metrica-sem-texto.md)).

A tela do item do acervo mostra só a versão pseudonimizada do texto, também à curadoria: a
sanitizada e a bruta não abrem nela. Prova isso o teste de banco
`ItemOffersOnlyTheVersionsCurationReaches`, em `ItemScreenRouteTests`.

Reversão de pseudônimo não é alcance de função nenhuma: é ato autorizado, tratado em
[reversão](007-reversao-da-pseudonimizacao.md).

## Quem impõe

Duas camadas, e importa saber qual delas segura.

A aplicação avalia a política antes do código da rota
([0002](../decisoes/0002-stack.md)): é a camada que dá a resposta certa e esconde o que não cabe na
tela. O banco impõe a mesma regra por política de linha com `FORCE`
([0006](../decisoes/0006-dominios-coexistem.md)): é a camada que segura quando a primeira está
errada — consulta sem o filtro não devolve material de outro domínio, não devolve nada.

A garantia do banco tem alcance certo. Cada transação diz quem pede, e o banco dá o domínio só a
uma pessoa ativa com concessão em vigor nele, a um trabalho do sistema nomeado numa lista fechada
ou à sonda do próprio banco que acha o domínio de um evento. Sem quem pede, ou com qualquer
outro, não aparece linha alguma, nem para o dono da tabela.
O banco segura o domínio e a pessoa, não a função: quem tem a função de avaliação e a concessão de
um domínio alcança no banco as linhas desse domínio, com o texto cifrado. Limitar a avaliação a
contagens, métricas e estado de campanha é trabalho da aplicação, e a cifra é o que sobra se ela
falhar. Provam o banco `ActorDeclarationTests` e `SecondLayerTests`.

## Onde isso não alcança

Quem administra o banco lê o que a função não concede, e a política limita o que esse acesso rende:
a chave não está no banco ([0003](../decisoes/0003-cifra-em-repouso.md)), então quem o alcança obtém
bytes — não o bruto, não o sanitizado, não o mapa de reversão e, a partir da fase 5, não o
pseudonimizado, cifrado com a chave do item ([0030](../decisoes/0030-qual-texto-fica-em-claro.md)).

Isso só continua verdade enquanto a guarda da chave e a credencial do banco estiverem em mãos
diferentes. É separação de pessoas, não mecanismo, e é a condição que faz a cifra valer na prática.

Quem administra põe a senha de outra pessoa só ao criá-la, e essa senha nasce vencida: quem entra
com ela só alcança a troca da própria senha e a saída até trocá-la. Vale também para a senha posta
por outra pessoa antes desta regra. A senha que vale passa a ser uma que só a pessoa conhece.

Na reposição, quem administra não escolhe nem vê a senha nova
([0079](../decisoes/0079-reposicao-por-link.md)). A senha em vigor deixa de valer, as sessões
acabam, e a pessoa recebe um link de uso único, por e-mail ou em mão, no qual ela mesma define a
senha. O banco guarda só o resumo do segredo do link. Na entrada seguinte, a pessoa vê o aviso da
reposição.

## Termo e finalidade

Antes da primeira concessão, a pessoa assume por escrito que não copia material para fora, não
tenta reidentificar ninguém e relata incidente ao perceber. Nada técnico impõe isso: o sistema
registra a concessão com referência ao termo, o que torna a falta **detectável, não impedida**.

Toda concessão declara uma finalidade em palavras, e acesso fora dela é violação mesmo quando
tecnicamente permitido. Fica no registro a finalidade vigente no momento do acesso — não a atual,
que pode ter sido reescrita depois.

## O que fica registrado

Quem, quando, qual item, sob qual finalidade. Leitura na tela de anotação também entra, e consulta
de métrica igualmente: sem isso não se responde quem viu o quê. O registro é gravado por extensão do
servidor, de modo que a aplicação não consegue omitir o próprio acesso, e é acrescentável como o
resto da cadeia. A finalidade não é copiada para cada evento: o evento de leitura leva a referência
`concessao/<id>` da concessão vigente da pessoa, e o banco recusa a leitura sem ela.

A consulta de métrica grava na cadeia o passo de leitura de métrica, com a concessão e, quando há,
o lote ou a campanha, na mesma transação da leitura; sem concessão não lê nada nem grava nada.
Provam isso os testes de banco `ProgressCountsTests` (a transação única, em
`MetricsReadAndItsRecordAreOneTransaction`) e `ProgressScreensRouteTests`, e, pela campanha,
`MeasurementReadingTests`;
`ReadSweepTests.EvaluationReachesNoTextByAnyRoute` prova que a avaliação é recusada em toda via de
texto.
