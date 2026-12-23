# 017 — O teste de mutação

> Operacional. 2026-10-26.

O teste de mutação altera o código de um módulo crítico e verifica se algum teste reclama. A lista
de módulos críticos é o campo **Crítica** dos arquivos de áreas da
[014](014-modulos-criticos-e-pisos.md); o piso de cobertura não a define.

## Regras

Este documento é lido pela verificação: a seção `## Regras` e as três frases em negrito abaixo, a
de sobreviventes, a do teto de tempo e a do argumento de `ConfigureAwait`. Mudança nelas segue o
mesmo formato.

A mutação roda sobre as áreas com `sim` em Crítica. Cada arquivo pertence a uma só área, a de
prefixo mais longo, como na cobertura: área aninhada, crítica ou não, sai da área que a contém, e
nenhum arquivo conta duas vezes.

Por módulo, no máximo **20 % dos mutantes gerados** podem sobreviver. Teto de tempo: **20 minutos
por módulo**, cada módulo no job da verificação, sem somar os outros: a matriz lê as áreas da 014.
O pull request não muta ([0065](../decisoes/0065-portao-rapido-e-regua-noturna.md)); a noturna e a
manual mutam todos inteiros, e o agregado "Mutação nos módulos críticos" só passa se eles passarem.
Exceder o teto é achado que reprova, nomeando o módulo e o tempo gasto. O tempo de cada módulo sai
no relatório do passo, e o do que passa de 17 minutos sem estourar sai também como aviso, que não
reprova. A área que estoura o teto declara `- Partes da mutação: N` no arquivo: o passo corta cada
arquivo C# entre os membros, e por dentro o membro longo demais, e passa os trechos ao Stryker como
`arquivo.cs{a..b}`, repartidos pelo peso ([039](039-repartir-a-mutacao.md)); a matriz abre um job
por parte, com o mesmo teto, projeto de teste e limite. A soma das partes é a da área. O corte por
tempo que sobrar numa noite se resolve reexecutando só a parte, como diz a 039.

No núcleo, em todos os módulos, a verificação não conta **o mutante `false`→`true` do argumento de
`ConfigureAwait`**: o host não tem contexto de sincronização, então esse mutante é equivalente por
construção e não entra como gerado nem como sobrevivente. Ele nem roda: a sua faixa vai ao Stryker
como excluída ([0095](../decisoes/0095-argumento-fora-da-regua-e-partes-pelo-tempo.md)). As demais
mutações da linha, como a remoção da instrução, contam como as outras, e a remoção do bloco também,
com duas exceções: fica fora da conta o bloco que contém esse argumento e nenhum outro mutante que
tenha rodado, e o bloco cujos mutantes de dentro rodaram todos em outra parte, por o membro estar
cortado. O Stryker ignora a remoção do bloco que tem outro mutante ativo dentro, e por isso esses
blocos nunca contaram; as exceções só mantêm isso.

O mutante equivalente que não é esse fica na conta, como sobrevivente, e é registrado no Motivo do
arquivo da área: o membro em que ele está, a mutação e por que nenhum teste a distingue.

## Qual suíte conta

Em cada módulo conta só a suíte do projeto dele, nas duas linguagens; módulo sem teste assim
reprova, e o sobrevivente que só teste de outro projeto mataria é do módulo, com teste próprio.

- **Núcleo:** o projeto de teste da área, se ela tem um próprio (`<Área>.Tests`, como
  `Core.Persistence.Migrations.Tests`), senão o da área mais próxima que a contém
  (`.Custody.Chain.Tests` para `.Custody.Chain.Append`), senão o do projeto do módulo
  (`<Projeto>.Tests`, ou o do projeto em que ele está aninhado), desde que referencie o módulo. As
  suítes transversais (`Core.Tests.Integration`, `Core.Tests.Properties`) não contam. Teste novo de
  banco entra no projeto da área que ele exercita (`.Migrations.Tests`, `.Custody.Chain.Tests`,
  `.ServerGuarantees.Tests`, `.Content.Tests` ou o da subárea do conteúdo, como
  `.Content.Reading.Tests`); o resto fica em `Core.Persistence.Tests`.
  O apoio comum (contêiner, `ScratchDatabase`) mora em `Core.Tests.Database`, que não é de teste.
  O Stryker.NET roda com um worker em todos os módulos: o veredito de um mutante em inicializador
  estático muda com o número de workers, e o resultado tem de ser o mesmo em duas rodadas. Nenhum
  mutante sai da conta por ser estático. O Stryker.NET reinicia o servidor de teste a cada mutante
  que estoura o timeout. Quando o projeto de teste referencia o Testcontainers, o passo entrega o
  token em `CDG_TEST_DATABASE_REUSE` e o projeto mantém imagem e contêiner com o nome dele, que
  valem além dos reinícios; o passo os remove ao fim, também se o Stryker falha ou passa do teto.
  Com o token, esse Postgres sobe com `fsync=off` e não espera o disco (decisão 0095).
  Sem a variável, cada execução sobe e descarta o seu Postgres; sem o `docker` no PATH, nada se
  reusa. Se a verificação morrer à força, ficam o contêiner `cdg-test-database-<token>` e a imagem
  `cdg-test-database:<token>`: ache-os com `docker ps -a --filter name=cdg-test-database-` e
  remova com `docker rm --force --volumes` e `docker rmi --force` (sem `--force`, o que roda fica).
- **Serviço:** os arquivos de teste que importam o módulo diretamente (`import language_service.x`,
  `from language_service.x import ...` ou `from language_service import x`), numa rodada do mutmut
  por módulo. Os testes que leem o texto do código-fonte ficam de fora: a mutação o reescreve.
