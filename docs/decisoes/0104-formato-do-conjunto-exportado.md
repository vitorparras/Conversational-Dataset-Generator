# 0104 — O conjunto exportado é um ZIP com JSON

> Decisão substituída por [0120](0120-ficha-do-conjunto-em-markdown.md) só quanto aos tipos de
> arquivo que o ZIP leva. 2026-12-26.

## Contexto

O requisito [014](../requisitos/014-exportacao-declara-o-recorte.md) deixa o formato do arquivo para
uma decisão. Ele precisa caber num arquivo só, ser lido sem programa nosso daqui a anos, guardar
texto com quebra de linha, aspas e emoji sem perda, e sair com os mesmos bytes sempre que o estado
for o mesmo.

## Decisão

**O conjunto sai num ZIP com arquivos JSON e JSON por linha, no esquema cdg-dataset/1.**

- O que cada arquivo tem está na [065](../operacao/065-formato-cdg-dataset-1.md).
- O resumo do conjunto é o SHA-256 da lista de resumos dos arquivos, que o `sha256sum` confere. Ele
  não cobre o manifesto, onde fica a marca da entrega ([0038](0038-marca-da-entrega-no-manifesto.md)),
  nem o ZIP.
- A versão segue a [0015](0015-versionamento-e-compatibilidade.md): campo novo que se pode ignorar
  sobe a menor; mudar nome, sentido ou ordem sobe a maior.

## Alternativas recusadas

- **CSV.** Cada programa trata de um jeito a quebra de linha dentro do campo, a planilha executa
  como fórmula o texto que começa por sinal de igual, e listas não cabem numa célula.
- **Um JSON só.** Trinta mil mensagens num objeto obrigam a ler tudo para ver uma linha.
- **Parquet ou SQLite.** Pedem biblioteca para abrir, e os bytes mudam com a versão dela.
- **Resumo do ZIP inteiro.** Os bytes da compressão mudam com a versão da biblioteca, e o manifesto
  muda a cada entrega.

## Consequências

- Quem recebe confere e lê com ferramentas comuns.
- **Piora:** o resumo não acusa mudança no manifesto. Para isso, quem confere compara com o registro
  de quem entregou.
- **Piora:** planilha não abre o conjunto diretamente.
- Entregue o primeiro arquivo, mudar o formato obriga a manter a leitura do antigo.

## O que reabre esta decisão

- A publicação em formato de intercâmbio de terceiro, que a 0015 já prevê.
- Um conjunto que não caiba na memória de quem o produz.
