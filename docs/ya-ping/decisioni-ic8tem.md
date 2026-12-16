---
name: yams-in-nbmodes-gplv3
description: "13/12/2026, IC8TEM vuole un programma nuovo solo meteor scatter (base NBMODES, calcoli YA-MS 1.8.34 in GPLv3); siamo ai bozzetti, niente codice"
metadata:
  node_type: memory
  type: project
  originSessionId: ba35dea4-5497-4f54-b4f8-c97400fb1907
  modified: 2026-12-13T11:39:33.222Z
---

Il 13/12/2026 IC8TEM ha deciso:
- i calcoli meteor scatter di YA-MS possono essere usati in GPLv3 («Sì, GPLv3»); YA-MS 1.8.34 è «tutto mia produzione», quindi si parte da quella e non dalla 1.8.27;
- la vista meteor scatter NON va dentro NBMODES ma in un software nuovo chiamato YA-PING (nome approvato il 13/12), con i soli modi MSK144, FSK441, JTMS, ISCAT, JT6M e le bande 28, 40, 50, 70, 144, 222, 432; «la base può essere NBMODES», prima servono bozzetti di grafica.

- grafica: bozzetto A «alla lettera» per la finestra principale (file YA-PING-bozzetti.html nelle note condivise local_5b482c1c…); le altre finestre (Tratta, Sked, KST, Log, Opzioni, C compatta) approvate il 13/12 («se applichi i bozzetti alla lettera ci siamo»; copia fissa: YA-PING-bozzetti-approvati-13dic.html); «non compilare nulla»;
- approvate anche («Sì, tutte e due», 13/12) due finestre nate da idee sue: orizzonte del terreno per scegliere un altro puntamento, mappa di ionizzazione presunta col nowcasting di YA-MS.
- trasmissione spenta di serie su 40, 70 e 222 MHz («sì», 13/12); orizzonte dal terreno Copernicus di LIVETROPOVHF o disegnato a mano («esatto»);
- GRAFICA UNICA simile a MSHV («abbiamo detto grafica unica simile a MSHV», 13/12): solo la disposizione A, niente viste da scegliere, la C compatta è tolta;
- frequenze dal foglio europeo V3 del 20/3/2025 («Sì, quelle del foglio», 13/12): MSK144 50.280 e 70.174 (Italia 70.210), non quelle di NBMODES;
- bordi sottili («vorrei bordi meno spessi», poi «Sì, vanno bene», 13/12): 1 pixel, pulsanti senza contorno, margini 8 pixel;
- 16/12: IC8TEM passa YA-PING a una sessione in cloud; tutto esportato in NBMODES-build\YA-PING-export (con LEGGIMI-PASSAGGIO.md e zip);
- piano a tappe: YA-PING-piano.md nella stessa cartella delle note.
- 16/12 (sessione in cloud): all'avvio la **Vista MSHV** di NBMODES («voglio solo la vista MSHV»), solo modi MS, e pillole «MSHV | YA-MS» per passare nella stessa finestra alla grafica di YA-MS («Approvo il bozzetto»: bozzetto-vista-mshv-pillole.html). Sostituisce la finestra A del 13/12 come schermata iniziale; HOT, lato A/B e fascia delle 24 ore restano nella grafica di YA-MS.

**Why:** YA-MS dalla 1.8.28 è PolyForm Noncommercial, che non si mescola con la GPLv3 di NBMODES/WSJT-X/MSHV: serviva il permesso dell'autore. Un programma basato su NBMODES deve essere GPLv3.

**How to apply:** nell'intestazione dei file portati scrivere che l'autore li concede in GPLv3. Codice da mercoledì 16/12/2026 («da mercoledì scrivi il codice»), dalla tappa 1 del piano. Budget: [[token-dic-13]]. Utenti con PC vecchi: [[target-old-pcs]].
