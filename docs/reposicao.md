# Reposição

A reposição abastece a Farmácia Central (997) e a Farmácia do Centro Cirúrgico (998) a partir do Fracionamento (1059). O que o Fracionamento não tem é pedido à CAF (999), no caso de medicamentos e soros, ou ao Almoxarifado (996), no caso de materiais. Este documento descreve as regras do cálculo. O uso das telas está no [guia](guia.md), e os contratos estão em [Contratos HTTP](api.md).

## Tipos de produto

O tipo separa a sugestão em **medicamentos**, **soros** e **materiais** e define a quem pedir quando falta no Fracionamento. Ele fica em `item_classifications` (migration `ClassifyProductTypes`): produto, tipo, espécie opcional, autor e data. Sem linha gravada, vale a sugestão do Fiora, calculada a cada leitura por `ProductTypeRules` (`Services/Replenishment/ProductTypes.cs`). A sugestão segue esta ordem:

1. **Espécie do MV** na posição de estoque mais recente em que o produto aparece. "Medicamento" sugere medicamento, ou soro quando o nome segue a regra dos soros (abaixo). Espécies de material hospitalar, equipamento de enfermagem, cirurgias, higiene, limpeza, expediente, impressos e laboratório sugerem material. Espécie, classe ou subclasse de soros ou de soluções parenterais sugerem soro. Bem permanente fica sem sugestão.
2. **Categoria do catálogo**: "Medicamentos e soluções farmacêuticas" sugere medicamento. As categorias de insumos, implantes, proteção, equipamentos, limpeza, expediente, identificação, TI, embalagens, rouparia, antissepsia, diagnóstico, esterilização e dispositivos de hemodiálise sugerem material. Nutrição clínica, concentrados de hemodiálise e uso não confirmado ficam sem sugestão.
3. **Nome**: a classificação automática do catálogo (medicamento comum, antibiótico, alta vigilância, controlado ou material).

A sugestão pelo nome, e o produto sem sugestão, aparecem **a confirmar** em Configurações → Tipos de produto. As que vêm da espécie do MV ou do catálogo já valem sem confirmação.

**Regra dos soros.** O nome precisa trazer soro, cloreto de sódio, NaCl, SF, SG, fisiológico, glicose, glicosado, dextrose, ringer, água destilada ou bidestilada, água para injeção, manitol, bicarbonato de sódio ou solução polieletrolítica, **e** um volume de 100 mL ou mais ("500ML", "1.000 ML", "1L"). A ampola de 10 mL continua medicamento.

**Espécie.** É opcional e serve só a medicamentos e soros: controlado, antibiótico, antifúngico, antiviral ou alta vigilância. A sugestão usa a categoria e o nome do catálogo, a subclasse do MV (psicotrópicos, controlados, antibióticos…) e listas de princípios ativos. Como o catálogo marca morfina e fentanil como alta vigilância antes de controlado, a lista de controlados da reposição inclui os opioides, os benzodiazepínicos e os demais itens da Portaria 344 comuns no hospital. Na reposição, só a espécie **controlado** pesa.

**Fora da reposição.** Controlados e produtos com **abastecimento direto no 997** não ficam no Fracionamento e não aparecem na sugestão. Quem grava medicamento sem espécie decide que ele não é controlado. Por isso a tela já traz a espécie sugerida ao gravar o tipo.

## Consumo por setor

A reposição usa o consumo por setor do R_SAI_SETOR_ESP_CONSO (`sector_consumptions`), atribuído ao estoque da farmácia que abastece o setor (`ConsumptionSectors`):

| Setor | Vai para | Quando |
| --- | --- | --- |
| Centro cirúrgico e kits de cirurgia, parto normal e cesariana | 998 | O produto está vinculado ao 998 |
| Demais setores assistenciais | 997 | O produto está vinculado ao 997 e o setor não tem estoque próprio vinculado ao produto |
| Farmácia, almoxarifado, fracionamento, CAF e áreas administrativas | Nenhum | O Almoxarifado abastece direto, ou o setor só movimenta estoque |

O centro cirúrgico é a exceção do 997. Se o produto não está vinculado ao 998, o consumo do centro cirúrgico não vai para a Farmácia Central. Um setor tem estoque próprio quando o produto está vinculado a um estoque de mesmo nome ou da mesma área (hemodiálise, CME e esterilização, nutrição e lactário). Nesse caso, o setor se abastece desse estoque.

Os nomes dos setores são lidos sem acento e sem pontuação. O centro cirúrgico é reconhecido por "centro cirúrgico", "C. cirúrgico" e "bloco cirúrgico". Os kits, por "kit" com cirurgia, parto ou cesárea, além de "parto normal" e "cesárea". Clínica cirúrgica e UTI cirúrgica continuam assistenciais e vão para o 997. A recuperação pós-anestésica, quando é um setor próprio, também vai para o 997.
