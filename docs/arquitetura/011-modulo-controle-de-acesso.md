# 011 — Módulo de controle de acesso

> Descrição. 2026-10-04.
> Estado no código: a aplicação nega por padrão em `core/src/Core.Host/Endpoints/ScreenGate.cs`,
> pela função e pelos domínios concedidos, e o banco força política de linha nas tabelas de
> conteúdo. As telas de acesso que faltam estão na [015](015-telas-administracao-tecnica.md). Ver o
> [acesso](../roadmap/006-acesso.md).

Controle de acesso não é etapa do pipeline: é condição de qualquer etapa. Por isso aparece em todos
os outros documentos desta pasta e não tem lugar na sequência.

Garante que a autorização é avaliada antes do código que faria o trabalho, e não dentro dele
([0002](../decisoes/0002-stack.md)). Condicional espalhada pelo caminho falha por omissão: o lugar
que esqueceu de verificar não acusa nada, apenas atende.

Garante que o padrão é negar ([requisito 017](../requisitos/017-acesso-negado-por-padrao.md)).
Operação nova que nenhuma política cobre nega, e a negativa não revela se o item existe. Num sistema
que libera por omissão, a próxima operação escrita nasce aberta e ninguém percebe até alguém
alcançar o que não devia; negar por omissão troca vazamento silencioso por erro visível no primeiro
uso legítimo.

Garante também que a concessão é por domínio
([0006](../decisoes/0006-dominios-coexistem.md)). A mesma pessoa pode ter alcance diferente em
domínios diferentes, e concessão, revogação e mudança de papel ficam registradas com quem fez,
sobre quem, quando e com que escopo.

Consome a identidade de quem pediu e o que foi pedido. Produz uma decisão e o registro dela: quem,
quando, qual item, sob qual finalidade declarada. Fala com todos os módulos e com a custódia — a
negativa é registrada tanto quanto a permissão, porque uma sequência de negativas é informação de
segurança, não ruído. A recusa de uma rota que existe, para uma sessão, entra na cadeia como evento
da pessoa sobre si mesma, com o motivo fechado e o modelo da rota sem as chaves, um por pessoa, rota
e motivo a cada minuto; a rota que não existe fica só no log, que nunca leva a pessoa. Cada rota tem
um motivo só, então o teto é um evento por pessoa e modelo de rota a cada minuto. Dos 58 modelos
atrás da sessão, as 10 páginas de todos só recusam a senha a trocar, que fica no log; os outros 48,
os de `RefusalReferenceTests`, são os que a cadeia recebe, e uma pessoa que percorra todos num
minuto grava no máximo 48 eventos. O percurso de `DeniedByDefaultWalkTests` afirma um evento por
modelo recusado. O item pedido pelo próprio endereço, sem versão ou na pseudonimizada, também
grava como rota não alcançada sempre que o domínio de trabalho não o mostra: o de outro domínio, o
de lote não aceito do próprio domínio e o número que não é de item nenhum. Os três gravam igual
porque separar o de outro domínio do que não existe exigiria ler os outros domínios. O número zero
ou negativo, outra versão e a falta de domínio de trabalho respondem como endereço inexistente, sem
gravar.

## Duas camadas, não uma

A aplicação decide por política declarada, e o banco decide de novo, por política de linha que vale
até contra o dono da tabela. Não é redundância desperdiçada: a segunda camada é o que sobra quando a
primeira tem defeito, e a primeira é o que dá mensagem inteligível onde a segunda recusaria em
silêncio. O banco não decide pelo papel da aplicação, e sim pela pessoa que a transação declara,
e a transação que não declara ninguém não vê nada.

Consulta que esqueça o domínio não devolve material de outro domínio. Não devolve nada — e essa
diferença entre "vazou" e "veio vazio" é o que faz o defeito aparecer em teste em vez de em
incidente.

## As operações que pedem mais

Decifrar o mapa de reversão revela identidade, e é o pedido mais sensível do sistema
([0003](../decisoes/0003-cifra-em-repouso.md)). Exportar é o de maior alcance, porque o resultado
sai do alcance do sistema. Os dois são autorizados caso a caso e registrados sempre.

## As funções moram na política, não aqui

Quais funções existem e o que cada uma alcança está declarado num lugar só, em
[privacidade](../privacidade/): anotação, arbitragem, curadoria do acervo, avaliação, auditoria e
administração técnica. Este módulo não guarda essa lista; aplica-a. Duas dessas funções não alcançam
conteúdo algum, e é de propósito — quem audita e quem administra o sistema não precisam ler material
para fazer o trabalho. Por isso não têm domínio e não recebem concessão.

As outras quatro valem por domínio: a concessão diz a função que a pessoa exerce naquele domínio,
e a concessão antiga, sem função, vale a do cadastro até vencer. A tela pergunta a função do domínio
de trabalho, e o esvaziamento e a reversão, a do domínio do item. O domínio de trabalho é o que o
seletor do cabeçalho escolhe entre os concedidos e fica guardado na sessão; sem escolha, vale o
primeiro concedido, e com um domínio só o seletor não aparece.

Reversão de pseudônimo não é alcance de função alguma: é ato autorizado por pedido. A distinção é o
que impede que a autorização se transforme em interruptor.
