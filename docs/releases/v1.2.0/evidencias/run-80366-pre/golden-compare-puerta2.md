# Comparativa de ejecuciones

- A: `C:\temp\MVP\DocumentIA.Batch\eval\runs\20261126-hibrido-v5-gpt56-luna-golden`
- B: `C:\temp\MVP\DocumentIA.Batch\eval\runs\20261202-150308-v1.2.0-pre-golden`
- Documentos evaluados en comun (interseccion por rel_path): 467

## TDN1

- Accuracy A: 64.67 % (302/467)
- Accuracy B: 64.88 % (303/467)
- b01 (A acierta, B falla): 3
- b10 (A falla, B acierta): 4
- McNemar exacto, p-valor de dos colas: 1.0000
- Veredicto: **diferencia dentro del ruido**


## TDN2

- Accuracy A: 39.61 % (185/467)
- Accuracy B: 39.19 % (183/467)
- b01 (A acierta, B falla): 2
- b10 (A falla, B acierta): 0
- McNemar exacto, p-valor de dos colas: 0.5000
- Veredicto: **diferencia dentro del ruido**


## Veredicto global

Basado en TDN2 (nivel mas fino): **diferencia dentro del ruido** (p=0.5000, umbral p<0.05). TDN1: **diferencia dentro del ruido** (p=1.0000).
