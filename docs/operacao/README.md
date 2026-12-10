# Operação

> Descrição. O que entra nesta pasta.

Como rodar, implantar, salvar em backup, restaurar e verificar o sistema em funcionamento.

Inclui o que precisa ser executado periodicamente — verificação de integridade da custódia, por
exemplo. **Verificação que existe mas nunca roda não é garantia**, e é aqui que se registra quando
e por quem ela roda.

## Índice

| # | Documento |
|---|---|
| [001](001-ambiente.md) | O ambiente que o sistema exige |
| [002](002-guarda-da-chave.md) | Guarda da chave |
| [003](003-rotacao-da-chave.md) | Rotação da chave |
| [004](004-perda-da-chave.md) | Perda da chave |
| [005](005-backup.md) | Backup |
| [006](006-restauracao.md) | Restauração |
| [007](007-verificacao-da-custodia.md) | Verificação periódica da custódia |
| [008](008-incidente-vazamento.md) | Incidente: suspeita de vazamento |
| [009](009-incidente-cadeia-quebrada.md) | Incidente: cadeia quebrada |
| [010](010-credencial-de-dono-do-banco.md) | A credencial de dono do banco |
| [011](011-servico-de-linguagem.md) | O serviço de linguagem no ambiente |
| [012](012-dependencias-e-analise-estatica.md) | Dependências e análise estática |
| [013](013-antes-de-publicar.md) | Antes de tornar o repositório público |
| [014](014-modulos-criticos-e-pisos.md) | Módulos críticos e pisos de cobertura |
| [015](015-medicao-do-modelo-de-linguagem.md) | Medição do modelo de linguagem |
| [016](016-migracao-do-esquema.md) | A migração do esquema do banco |
| [017](017-teste-de-mutacao.md) | O teste de mutação |
| [018](018-pasta-do-servico.md) | A pasta do serviço de linguagem |
| [019](019-leitura-da-tabela-pelo-floors.md) | O que o passo floors lê nos arquivos de áreas |
| [020](020-codigo-no-repositorio.md) | O código no repositório: árvore, comandos e o que reprova |
| [021](021-subir-o-nucleo-publicado.md) | Subir o núcleo publicado |
| [022](022-conferir-o-nucleo-publicado.md) | Conferir o núcleo publicado |
| [023](023-iniciar-o-nucleo-publicado.md) | Iniciar o núcleo publicado |
| [024](024-arquivos-de-custodia-da-chave.md) | Arquivos de custódia da chave |
| [025](025-certificado-do-canal-cifrado.md) | Certificado e chave do canal cifrado |
| [026](026-rotacao-da-epoca.md) | Rotação mensal da época das chaves de item |
| [027](027-criar-dominio.md) | Criar domínio: rótulos no arquivo de custódia, depois o banco |
| [028](028-criar-primeira-pessoa.md) | Criar a primeira pessoa: pela tela, com o código do servidor, ou pelo comando |
| [029](029-pessoas-pela-rota.md) | Pessoas seguintes: criar pela tela, desativar e repor a senha pelas rotas com sessão |
| [030](030-selo-manual.md) | O selo na instalação com selo manual: emitir, guardar fora da base e confirmar |
| [031](031-recifrar-dominio.md) | Recifrar um domínio: reembrulhar as chaves sob a geração nova, em lotes |
| [032](032-conta-do-nucleo.md) | A conta do núcleo: não é root, lê o registro do servidor pelo grupo e não o grava |
| [033](033-primeira-pessoa-numa-maquina-operada-de-fora.md) | A primeira pessoa numa máquina operada de fora: senha em arquivo, não no terminal |
| [034](034-roteiro-de-usabilidade.md) | Roteiro de usabilidade de uma tela: modelo que as telas seguintes preenchem |
| [035](035-registro-do-ensaio.md) | Registro do ensaio de recuperação: as recusas e a porta da ingestão |
| [036](036-formato-cdg-conversa-1.md) | O formato cdg-conversa/1 da conversa exportada: o que o arquivo tem e o que o leitor recusa |
| [037](037-roteiro-de-usabilidade-da-entrada-e-da-saida.md) | Roteiro de usabilidade da entrada e da saída |
| [038](038-roteiro-de-usabilidade-da-navegacao.md) | Roteiro de usabilidade da navegação e da página inicial |
| [039](039-repartir-a-mutacao.md) | Repartir a mutação de uma área em partes: a unidade, o peso e o corte da lista estática |
| [040](040-roteiro-de-usabilidade-da-conta.md) | Roteiro de usabilidade da conta, da troca da senha e das sessões |
| [041](041-roteiro-de-usabilidade-da-configuracao-e-do-estado.md) | Roteiro de usabilidade da configuração em vigor e do estado do sistema |
| [042](042-roteiro-de-usabilidade-da-tela-de-pessoas.md) | Roteiro de usabilidade da tela de pessoas, listar e cadastrar |
| [043](043-roteiro-de-usabilidade-dos-dominios-e-da-custodia.md) | Roteiro de usabilidade dos domínios e da custódia |
| [044](044-roteiro-de-usabilidade-do-esvaziamento.md) | Roteiro de usabilidade do esvaziamento do item por identificador |
| [045](045-roteiro-de-usabilidade-dos-avisos.md) | Roteiro de usabilidade dos avisos |
| [046](046-roteiro-de-usabilidade-dos-lotes.md) | Roteiro de usabilidade da lista de lotes |
| [047](047-roteiro-de-usabilidade-do-selo.md) | Roteiro de usabilidade do selo da custódia |
| [048](048-roteiro-de-usabilidade-da-alteracao-de-configuracao.md) | Roteiro de usabilidade da alteração de configuração pela tela |
| [049](049-aplicador-da-configuracao.md) | O aplicador da configuração: a conta que escreve o arquivo e o papel do banco que só lê |
| [050](050-arquivo-e-servico-do-aplicador.md) | O arquivo e o serviço do aplicador |
| [051](051-o-que-o-aplicador-faz-e-recusa.md) | O que o aplicador faz, o que recusa e o que fica registrado |
| [052](052-imagem-do-banco-de-teste.md) | A imagem do banco de teste na verificação: quem publica e quem só lê |
| [053](053-medicao-da-correferencia.md) | Medição da correferência |
| [054](054-mutacao-sem-cobertura.md) | Mutação sem a cobertura por teste: a parte só de suíte e a parte do diff sem código |
| [055](055-parte-sem-mutante-que-conte.md) | Parte da mutação noturna sem mutante que conte: quando passa e quando reprova |
| [056](056-medicoes-do-peso-da-mutacao.md) | As medições que fixaram o peso da mutação |
| [057](057-abrir-o-envio-numa-instalacao-nova.md) | Abrir o envio numa instalação nova: a amostra sintética, o ensaio e o registro |
| [058](058-conceder-dominio.md) | Conceder domínio a uma pessoa, até um dia, e revogar |
| [059](059-verificacao-local-e-ci.md) | Verificação local e CI: o que cada passo confere |
| [060](060-configuracao-do-nucleo.md) | Configuração do núcleo: cada chave e o que ela recusa |
| [061](061-banco-e-servico-em-desenvolvimento.md) | Banco e serviço de linguagem em desenvolvimento |
| [062](062-incidente-no-projeto.md) | Incidente no projeto: vulnerabilidade, segredo, conta comprometida e dependência maliciosa |
| [063](063-revisao-de-seguranca-da-fase.md) | Revisão de segurança ao fechar a fase: ameaças novas, alertas e itens do ASVS |

Ver [regras de escrita](../regras-de-escrita.md).
