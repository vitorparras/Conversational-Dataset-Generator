# 0079 — A reposição de senha emite um link de uso único

> Decisão vigente. 2026-12-13. Completa as decisões 0029 e 0035.

## Contexto

A [decisão 0029](0029-identidade-e-sessao.md) faz da reposição um ato administrativo registrado, e a
[0035](0035-reposicao-encerra-sessoes.md) a faz encerrar as sessões da pessoa. Nenhuma das duas diz
quem escolhe a senha nova. Até aqui, quem administra a punha, e essa senha nascia vencida
([política de acesso](../privacidade/006-acesso.md)). Mesmo vencida, ela deixa quem a pôs entrar como
a pessoa até a troca.

## Decisão

**Quem administra repõe a credencial sem nunca escolher nem ver a senha nova.** A reposição emite um
link de uso único. Na mesma transação, a senha em vigor deixa de valer, as sessões da pessoa acabam
e a cadeia de custódia recebe o ato, com quem repôs, para quem, quantas sessões acabaram e a via de
entrega.

O link leva um segredo de 32 bytes do gerador criptográfico. O banco guarda só o resumo SHA-256
dele, e o segredo não vai à cadeia nem ao log. Ele viaja no endereço do link, mas a página que o
recebe não o repete no endereço da resposta nem o manda a outro site. Vale uma vez, até o prazo que
a instalação declara em `Passwords:ResetLinkLifetime`, sem valor padrão e de no máximo um dia, e só
o mais novo da pessoa vale. Código usado, vencido, trocado por um mais novo ou inventado recebe a
mesma resposta, a da página que não existe. O link aponta para o endereço público que a
instalação declara em `Passwords:ResetLinkAddress`, também sem valor padrão, e nunca para o host
que a requisição traz.

Com servidor de e-mail declarado e endereço cadastrado, o link vai por e-mail
([política 009](../privacidade/009-endereco-de-email-de-quem-opera.md)). Sem um deles, a tela da
reposição mostra o link uma vez, na resposta, sem cache, para entrega em mão. A via registrada é a
escolhida na emissão; se o envio falha, a tela oferece a entrega em mão, e o log diz só que o envio
falhou, sem endereço nem link.

A pessoa abre o link e define a senha nova. A definição é dela na cadeia, então a senha não nasce
vencida. A senha inicial do cadastro não muda.

## Recusados

**Manter a senha posta, vencida.** Ela some no primeiro uso, mas até lá quem a pôs entra como a
pessoa e age em nome dela. A troca obrigatória limita o tempo da falha e não a remove.

**Gravar o segredo, cifrado ou não.** O banco só precisa conferir o código que chega. Com o resumo,
quem lê a tabela não tem link que funcione.

**Link sem prazo.** O link esquecido numa caixa de e-mail ou num papel continuaria valendo. O prazo
fecha essa porta, e o teto de um dia impede uma instalação de abri-la de novo.

## Consequências

A rota JSON que punha a senha de outra pessoa sai. Quem administra entrega o link e não sabe a
senha, e a pessoa que perde o link precisa de uma reposição nova.

Uma instalação sem servidor de e-mail depende da entrega em mão, que expõe o link a quem o carrega
até a pessoa definir a senha. O prazo curto e o uso único limitam essa exposição.
