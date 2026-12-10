# Política de segurança

Este projeto trata de dados que podem conter informação pessoal sensível, inclusive sobre
investigações. A superfície de risco não é só o software: é o dado.

## Relatar uma vulnerabilidade

**Não abra issue pública.** Use
[Security Advisories](https://github.com/vitorparras/Conversational-Dataset-Generator/security/advisories/new),
que permite discussão privada. Se não puder usar esse recurso, escreva para
[cdg@vitorparras.com](mailto:cdg@vitorparras.com).

Inclua o que observou, como reproduzir, o impacto que enxerga e a versão. Se houver suspeita de
exposição de dado pessoal, diga isso na primeira linha — muda a prioridade.

Resposta esperada em até sete dias.

## Prazos e triagem

A correção chega ao `main` no prazo da gravidade, contado da triagem que confirma a vulnerabilidade:

| Gravidade | Prazo |
|---|---|
| Crítica | 7 dias |
| Alta | 30 dias |
| Média | 90 dias |

A gravidade é a do alerta que aponta a vulnerabilidade; no relato privado, a que o projeto atribui
na triagem, na escala do Security Advisory. Baixa entra na fila comum, sem prazo próprio. Suspeita
de exposição de dado pessoal não espera prazo: é incidente.

Toda semana o dono do repositório tria os alertas abertos do CodeQL, do SonarCloud e do
Dependabot. Cada um vira correção, com o prazo da gravidade, ou é dispensado no próprio alerta com
o motivo; dependência vulnerável sem correção segue
[dependências e análise estática](docs/operacao/012-dependencias-e-analise-estatica.md).

O que o projeto faz diante de um incidente está em
[incidente no projeto](docs/operacao/062-incidente-no-projeto.md); o que cada fase revisa ao
fechar, em [revisão de segurança da fase](docs/operacao/063-revisao-de-seguranca-da-fase.md).

## Versões suportadas

Ainda não há versão publicada: a correção vai para o `main`. A partir da primeira versão, recebem
correção o `main` e a última versão publicada.

## O que conta como vulnerabilidade aqui

Além das classes usuais, e com prioridade mais alta:

- **Vazamento de dado pessoal** — dado identificável em registro, mensagem de erro, exportação ou
  resposta de interface
- **Falha de pseudonimização** — entidade que deveria ser substituída passando adiante, ou
  substituição reversível sem autorização
- **Quebra de cadeia de custódia** — alteração sem rastro, ou falha que impeça distinguir acidente
  de adulteração
- **Falha de isolamento entre domínios** — material de um domínio alcançável a partir de outro
- **Cifra ausente ou ineficaz** — dado sensível legível fora do ambiente, chave derivável de
  material acessível

A terceira merece destaque: defeito que destrói a capacidade de distinguir erro de fraude é tratado
como vulnerabilidade, não como falha comum.

## O que não entra neste repositório

Nem em código, nem em teste, nem em exemplo, nem em documentação: nome de pessoa real, endereço,
documento de identidade, telefone, texto de material real, chave, senha, credencial — mesmo expirada
— e caminho absoluto de máquina.

A verificação automática reprova o pull request que os contenha.

## Dados e acesso

O material não é distribuído com a ferramenta, e não há instância pública. O acesso pressupõe
solicitação formal, contrato assinado restringindo o uso a finalidade acadêmica ou de pesquisa, e
registro de quem acessou, quando e com que finalidade.

As políticas estão em [`docs/privacidade/`](docs/privacidade/).

## Se você encontrou dado sensível no repositório

Trate como incidente: **não abra issue, não comente em pull request, não cite o conteúdo** em lugar
público. Avise por Security Advisory ou pelo e-mail acima, dizendo onde está sem reproduzir o
dado, e aguarde confirmação antes de qualquer divulgação.

Dado exposto em Git permanece no histórico mesmo após remoção do arquivo — a correção exige
reescrita de histórico e precisa ser coordenada.
