# 002 — Fronteiras e contratos

> Descrição. 2026-11-17.
> Estado no código: a fronteira com o serviço existe (`core/src/Core.Boundary`); do banco, só o esquema (`core/src/Core.Persistence/Migrations/Sql`). Ver a [fundação](../roadmap/001-fundacao-verificavel.md).

Fronteira explícita é o que permite trocar uma parte sem reabrir as outras. Aqui ela tem quatro
naturezas, e confundi-las é o jeito mais comum de perder a independência que o desenho pretende.

## Entre o núcleo e o serviço de linguagem

É a única fronteira de processo, e a única em que dado pessoal sai do processo que detém a chave. O
contrato está na [decisão 0011](../decisoes/0011-protocolo-com-o-servico-de-linguagem.md); aqui importa a forma.

O serviço devolve apontamentos — onde começa e termina cada trecho reconhecido, de que tipo, e a
classe gramatical e a função sintática do núcleo da ocorrência
([0018](../decisoes/0018-contrato-da-fronteira.md)) —, nunca texto transformado. Quem substitui,
pseudonimiza e guarda o mapa de reversão é o núcleo, porque é o lado que tem a chave. Um índice
deslocado anonimiza o pedaço errado do texto, e por isso o núcleo confere que as posições recebidas
caem dentro do trecho enviado. A unidade do deslocamento é ponto de código, e converte o lado que
indexa diferente: o núcleo ([0011](../decisoes/0011-protocolo-com-o-servico-de-linguagem.md)).

Atravessam o trecho, o idioma, a versão do contrato e uma referência opaca, que só o núcleo mapeia
ao material — e nada que o situe: nem identificador de material, de domínio, de pessoa ou de
anotador ([0011](../decisoes/0011-protocolo-com-o-servico-de-linguagem.md)). O serviço não sabe de
quem é o texto nem de onde veio, não grava e não guarda nada do acervo depois de responder —
comprometê-lo rende texto sem procedência, ver
[texto fora do banco](../privacidade/003-texto-fora-do-banco.md).

Texto não sanitizado atravessa aqui, e é o ponto mais frágil do desenho. Nem texto nem deslocamentos
entram em registro: deslocamento com tipo, somado ao texto do núcleo, reconstrói o dado pessoal
([requisito 021](../requisitos/021-registro-sem-dado-pessoal.md)). O transporte é local por
condição, não por conveniência — a cifra protege o repouso, não o que trafega entre processos.

Resposta ausente ou malformada não é o mesmo que nenhuma ocorrência: na primeira o material é
recusado e a ingestão para, com a causa e a referência da recusa, em vez de deixar passar texto como
se estivesse limpo ([0011](../decisoes/0011-protocolo-com-o-servico-de-linguagem.md)). Quem pede de
novo cita essa referência para retomar, e o registro liga as duas.

## Entre módulos, dentro do núcleo

Nenhum módulo lê a tabela interna de outro. O que atravessa é o material como o anterior o deixou,
mais o registro do que foi feito com ele — e cada módulo declara três coisas, por onde se verifica
se é substituível: a condição de entrada que exige, a garantia que dá na saída, e o que registra. O
critério de saída chega pronto à exportação, que não o recalcula; as medidas que vão no conjunto ela
refaz dos arquivos dele, com as mesmas contas das telas. Por isso `Core.Export` usa o
`Core.Agreement`, que é só conta, e é o único módulo a usar outro sem ser por contrato
([0105](../decisoes/0105-medidas-do-conjunto-exportado.md)). O
projeto `<Módulo>.Contracts` do módulo leva tipos e funções puras, sem E/S: a decisão que banco e domínio tomam igual mora ali ([0055](../decisoes/0055-recusas-da-revisao-em-contrato-da-ingestao.md)).

## Com o banco

O banco não é área de trabalho compartilhada: todo acesso a conteúdo passa pela política de linha do
domínio, que vale mesmo contra o dono da tabela
([0006](../decisoes/0006-dominios-coexistem.md)) — consulta que esqueça o domínio não devolve nada,
em vez de devolver material de outro. E a cifra fica do lado de fora: o que é sensível chega e sai
cifrado, a chave nunca cruza ([0003](../decisoes/0003-cifra-em-repouso.md)), e filtrar texto bruto
deixa de ser consulta — é decifrar na aplicação e filtrar lá.

## Com o mundo, na saída

O dataset exportado deixa o sistema e não volta. Dali em diante nada no sistema o corrige, e por
isso ele carrega a própria procedência: o recorte de domínios, as taxonomias vigentes, as contagens
e a referência de integridade. Ver [exportação](010-modulo-exportacao.md).
