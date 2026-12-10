# Regras de escrita

> Operacional. Vale para todo documento deste repositório.

A verificação automática (`tools/verify-docs/verify.py`) reprova quem viole as regras 1,
4, 5 e 7. **As outras — 2, 3, 6, 8 e 9 — dependem de quem revisa**, e custam mais ao se perder.

## 1. Declare a autoridade

Logo após o título, uma linha de citação diz se o documento vincula — `> Decisão vigente.
2026-10-04.`, e nada entre ela e o título. Sem ela a verificação reprova.

Vocabulário fechado: `Norma vigente` · `Norma substituída por X` · `Norma revogada` ·
`Norma pendente` · `Decisão vigente` · `Decisão substituída por X` · `Decisão revogada` ·
`Decisão pendente` · `Descrição` · `Histórico` · `Operacional`.

`Descrição` descreve o sistema: se divergir do código, o código ganha. `Histórico` nunca é regra.
**`pendente` é para quando a pendência é a própria decisão**, e o documento existe para dizer o que
falta saber. Decisão que vale e deixou consequência para depois é vigente, com a pendência no corpo.

## 2. Documento curto

Até **60 linhas**, relatado sem reprovar. Decisão, requisito ou política que passa disso está se
justificando demais, e se a vigésima linha ainda não disse o que foi decidido, o documento falhou.
Documento histórico é exceção: não se divide nem se resume, porque isso falsificaria o registro.

## 3. Um fato, um lugar

Os demais documentos referenciam; nunca copiam. Duas cópias divergem com o tempo, e a divergência só
aparece quando alguém age sobre a versão errada.

## 4. Nada de dado pessoal, segredo ou caminho de máquina

Nem em exemplo, nem em teste, nem em documentação. Exemplos usam identificadores sintéticos
(`PESSOA_1`, `REMETENTE_A`), nunca nomes plausíveis — um nome inventado pode coincidir com pessoa
real. É a regra sem margem de discussão.

## 5. Só cite o que existe

Arquivo, caminho, classe ou identificador citado em `código inline` precisa existir; a verificação
confere caminho e nome composto, o resto fica com quem revisa. O que não existe se cita em prosa.

## 6. De fora, só o que se confere pela citação

Lei, por número e artigo, e norma, por número e ano, com link oficial; obra, por autores, título,
veículo, ano e DOI quando houver ([0068](decisoes/0068-referencia-externa-conferivel.md)). Fica fora o que quem clona não consulta e o que não se conferiu.

## 7. Formatação

Até 100 colunas por linha, exceto tabela, link e bloco de código. Espaços, nunca tab. Sem espaço no
fim da linha. No máximo duas linhas vazias seguidas. Arquivo termina com quebra de linha.

## 8. Nomes de arquivo

`NNN-slug.md`, numeração sequencial nunca reutilizada, slug em minúsculas com hífens, sem acento.
Documento substituído mantém o número e muda a linha de autoridade.

## 9. Idioma

Português, com acentuação correta, no que a pessoa lê; inglês, fora de `docs/`, no que a ferramenta resolve — ver [decisão 0039](decisoes/0039-idioma-do-codigo-e-do-texto.md). O README da raiz é a exceção, em inglês, com uma versão por idioma ([decisão 0067](decisoes/0067-readme-em-ingles.md)).
