# YA-PING - avvisi di licenza / licence notices

Copyright (c) 2026 Costantino Cerrotta IC8TEM (https://github.com/ic8tem/YA-PING)

YA-PING è software libero: GNU General Public License versione 3 o successiva (file LICENSE).
Distribuito senza alcuna garanzia. / Free software under the GNU GPL v3 or later, without any warranty.

## Parti che vengono da altri programmi
- **Decoder MSK144, FSK441, JTMS, ISCAT, JT6M** (src/Dsp): porting in C# dei decoder di **MSHV** di Hrisimir Hristov
  **LZ2HV** (GNU GPL v3), dalla copia con le modifiche IC8TEM contenuta in NBMODES-IC8TEM (mshv/HvDecoderMs, MSHV 2.76.7).
  MSHV a sua volta deriva da WSJT/WSJT-X di Joe Taylor **K1JT** e del WSJT Development Group (GNU GPL v3).
- **Macro Tx e sequenza dei modi a testo libero** (src/Seq/MsSeq.cs): porting di widgets/NbmFsk441Seq.cpp di NBMODES-IC8TEM
  (IC8TEM, GPL v3); macro di serie e segnaposto da MSHV di LZ2HV (GPL v3).
- **ZAP delle portanti e NB2** (src/Dsp/MsCleaner.cs): porting di lib/nbm_mscleaner.cpp di NBMODES-IC8TEM (IC8TEM, GPL v3).
- **Calcoli di previsione, finestra Tratta e sciami** (src/Core, src/Controls, src/UI): da **YA-MS 1.8.35** di
  Costantino Cerrotta IC8TEM. YA-MS è distribuito con la PolyForm Noncommercial License 1.0.0; l'autore, titolare
  di tutti i diritti, concede queste parti a YA-PING sotto GNU GPL v3 (permesso scritto anche in testa ai file).
- **data/grid_data.bin**: da JTDX, GNU GPL v3 (data/grid_data.bin.GPL-3.0.txt).
- Avalonia UI, GeographicLib.NET e il runtime .NET: licenza MIT. Carattere Inter: SIL Open Font License 1.1.

Crediti delle fonti scientifiche (McKinley, ITU-R P.843, DJ5HG, radar di Collm, IMO...): nel programma,
finestra Tratta e sciami > Documenti tecnici > Crediti.
