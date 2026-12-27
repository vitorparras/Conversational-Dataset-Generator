# 012 — Enquadramento legal

> Descrição. 2026-12-10.

Os dispositivos de lei e a norma técnica que tratam dos mesmos assuntos que as políticas de
[privacidade](../privacidade/README.md), e onde o projeto trata cada um. O quadro aponta
correspondência; não afirma que uma instalação cumpre a lei. As citações seguem a
[decisão 0068](../decisoes/0068-referencia-externa-conferivel.md).

## Lei Geral de Proteção de Dados Pessoais

[Lei nº 13.709/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm).

| Dispositivo | O que diz | Onde o projeto trata |
|---|---|---|
| art. 5º, I e II | Define dado pessoal e dado pessoal sensível | [Privacidade 001](../privacidade/001-dado-pessoal.md) |
| art. 5º, III e XI; art. 12 | Define dado anonimizado e anonimização; o dado anonimizado não é dado pessoal, salvo se a anonimização for revertida com meios próprios ou puder sê-lo com esforços razoáveis | [Decisão 0012](../decisoes/0012-pseudonimizacao-reversivel.md): o projeto pseudonimiza, não anonimiza |
| art. 13, §4º | Define pseudonimização: a associação ao indivíduo só volta com informação adicional mantida em separado, em ambiente controlado e seguro. Vale para os efeitos do art. 13, sobre estudos em saúde pública | [Decisão 0012](../decisoes/0012-pseudonimizacao-reversivel.md) e [privacidade 007](../privacidade/007-reversao-da-pseudonimizacao.md) |
| art. 7º, IV; art. 11, II, c | Admitem o tratamento para estudos por órgão de pesquisa, com anonimização sempre que possível | [Decisão 0028](../decisoes/0028-guarda-descarte-e-esvaziamento.md) declara a pesquisa científica como razão do tratamento; a base legal é a que cada instalação declara, e esta é a que a ficha do conjunto exportado traz quando nenhuma é declarada ([060](../operacao/060-configuracao-do-nucleo.md)) |
| art. 4º, III, d | A lei não se aplica ao tratamento feito para fins exclusivos de investigação e repressão de infrações penais | As políticas de privacidade não fazem exceção para esse caso |
| art. 46 | Exige medidas de segurança, técnicas e administrativas, contra acesso não autorizado e tratamento inadequado ou ilícito | [Privacidade 003](../privacidade/003-texto-fora-do-banco.md) e [006](../privacidade/006-acesso.md) |
| art. 48 | O controlador comunica à autoridade nacional e ao titular o incidente que possa causar risco ou dano relevante | [Decisão 0021](../decisoes/0021-comunicacao-de-incidente.md): comunica-se a instituição, que avalia o limiar legal de notificação |

## Cadeia de custódia no Código de Processo Penal

[Decreto-Lei nº 3.689/1941, arts. 158-A a 158-F](https://www.planalto.gov.br/ccivil_03/decreto-lei/del3689.htm),
incluídos pela Lei nº 13.964/2019. O art. 158-A define a cadeia de custódia como os procedimentos
que mantêm e documentam a história cronológica do vestígio, do reconhecimento até o descarte; o
art. 158-B a divide em dez etapas: reconhecimento, isolamento, fixação, coleta, acondicionamento,
transporte, recebimento, processamento, armazenamento e descarte.

A custódia do projeto ([privacidade 004](../privacidade/004-cadeia-de-custodia.md)) começa no
material como chegou à ferramenta, já coletado. As etapas anteriores ao recebimento acontecem fora
dela, e a ferramenta não as registra nem as substitui. O descarte do material segue a
[decisão 0028](../decisoes/0028-guarda-descarte-e-esvaziamento.md).

## Evidência digital na ISO/IEC 27037

[ISO/IEC 27037:2012](https://www.iso.org/standard/44381.html), *Information technology — Security
techniques — Guidelines for identification, collection, acquisition and preservation of digital
evidence*, 1ª edição, outubro de 2012. A página oficial devolve 403 à leitura automática; número,
título, edição e data foram confirmados no [catálogo da IEC](https://webstore.iec.ch/en/publication/11317).

Pelo título, a norma dá diretrizes para identificar, coletar, adquirir e preservar evidência
digital. O que o projeto preserva do material que recebe está em
[privacidade 004](../privacidade/004-cadeia-de-custodia.md).
