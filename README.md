# Storypinner

Un spatiu VR al tau, in care iti aranjezi cu mainile pozele si textele de pe calculator, iar aplicatia te ajuta sa legi ideile intre ele si sa continui o poveste pe care ai scris-o.

**Meta Quest 2, Hand Tracking** (tema Innovative User Experience)

Team members: Aluculesei Robert (proiect individual)

## Document

State of the art, features, user journey, componente, moodboard si tehnologii:
https://docs.google.com/document/d/1ISRN_SnLLyiOWoaZlD__LqiLcTXfk2tYprkik-1qxUc/edit?usp=sharing

Tema 5 - Main Modules (user story map, journey maps, storyboard, planul de asset-uri):
https://docs.google.com/document/d/1Y4efqNdeUUfywyRKNcmhAzpjsgUnVZtKMHkzw0swKtA/edit?usp=sharing

Storyboard-ul (schitele din document) e in `docs/storyboard`, desenat cu `docs/tools/storyboard.py`.

Prezentarea e facuta de `docs/tools/deck_v5.js` (pptx-ul si pozele lui nu sunt in repo).

Video demo: https://youtu.be/Ni51JhaWoIg

## Ce este Storypinner

Un mind palace (metoda locilor) e un truc vechi de memorie: iti imaginezi un loc pe care il stii bine si lasi fiecare lucru de tinut minte undeva in el. Cand treci prin locul acela in minte, iti aduci aminte de ele.

Storypinner face locul acela real. Nu iti imaginezi camera, stai in ea. O imagine lasata langa fereastra e tot acolo si saptamana viitoare, asa ca memoria lucreaza cu spatiul, nu cu o lista. Te ajuta si la imaginatie: ideile stau in jurul tau si le vezi pe toate deodata.

E un colt al tau, pe care il poti schimba mai mult decat propria casa: pui imagini oriunde, aduci modele 3D facute de tine, decorezi. Acolo povestile tale prind viata ca idei care se ramifica, explorezi imagini analizate local pe PC-ul tau si ai totul la un loc: imagini, Pinterest, notite, carti.

Acum e mic: o camera intunecata, o fereastra si un inel de carduri. Dar e gandit sa creasca intr-un loc pe care il simti al tau.

## Ce merge acum (prototipul)

O camera mare si intunecata, noaptea, cu o fereastra uriasa si luna. Dai din cap ca sa intri, bati din palme si imaginile apar intr-un inel in jurul tau.

- Doua surse de imagini: biblioteca de pe PC (Soft Shape) si board-urile tale de pe Pinterest, live
- Point + pinch prinde un card; tragi mana inapoi ca sa-l aduci aproape, cu doua maini il mari
- Il lasi si ramane plutind acolo; se salveaza si e tot acolo data viitoare. Tap pe el: detalii, salvare locala sau pe board
- Flick (frecat degetul mare de aratator, apoi pocnit) arunca un card; un pumn in urmatoarele 3 s il aduce inapoi in fata ta
- Pinch in gol si misti mana: rotesti inelul
- Doar maini (hand tracking), fara controllere; merge prin Link sau ca APK pe Quest, care ajunge la PC prin Tailscale

Fata de Tema 5, prezentarea partiala s-a mutat: intai inelul de carduri si Pinterest, iar raftul cu sertare, firele si AI-ul vin dupa.

## De ce VR

Pe ecran vezi cateva imagini odata si dai scroll la nesfarsit. Aici ai 60 de carduri in jurul tau deodata, iti amintesti unde ai lasat fiecare card (memorie spatiala), lucrezi doar cu mainile, ca si cu poze printate pe un birou, si nu te distrage nimic altceva. AR nu ajuta: camera reala e mica si plina, cardurile au nevoie de un loc calm si intunecat.

## Facut de mine / preluat

- Facut de mine: graybox-ul camerei (script Blender + layout), materialele, luna si ceata volumetrica, toata interactiunea cu mainile (raza, pinch, flick, pumn, clap, prindere, marire cu doua maini, rotirea inelului), UI-ul (inelul, bara de jos, board-urile, detaliile), fix-urile pentru Quest (head tracking de rezerva, mainile, incarcarea imaginilor), serverul Soft Shape
- Preluat: Unity (URP, OpenXR, XR Hands), XR Interaction Toolkit 3.6.1 (rig-ul din Hands Interaction Demo, XR Device Simulator doar in editor), sample-ul HandVisualizer din XR Hands (mesh-ul mainilor), setup-ul de la laboratoare; imaginile vin din biblioteca mea si de pe Pinterest

## Ideea completa

O camera virtuala in care fisierele de pe PC apar ca niste carduri. Le prinzi cu mana, le lipesti pe pereti sau le lasi sa pluteasca.

- Fire si drumuri: legi texte intre ele cu fire, alegi dintr-un dropdown ce sa faca AI-ul (Continua textul, Scoate idei sau un prompt facut de mine) si primesti 3 drumuri pe care poate merge povestea.
- Imagini si taguri: apesi pe o imagine si vezi descrierea si tagurile ei; apesi pe un tag si vezi alte imagini, taguri sau fisiere legate de el. Un + langa card da sugestii.
- Cartea ca lant: un text lung e impartit in scene, puse in ordine si deja legate.

Prezentare partiala: camera, cardurile din fisierele de pe PC, prinderea si lipirea cu mainile, firele, dropdown-ul cu Continua textul, notita noua si salvarea camerei.

Prezentare finala: drumurile multiple, prompturile mele, descrierea si tagurile, butonul +, imaginile asemanatoare, cartea ca lant si studiul.

## Structura

- `Unity/` - aplicatia VR (Unity 6000.6.4f1, URP), pornita de la setup-ul de la laboratoare: XR Interaction Toolkit 3.6.1, OpenXR 1.18.0, XR Hands; pe PC (Link) si pe Android (APK pentru Quest, cu Meta Quest feature, hand tracking si Meta Hand Tracking Aim)
  - `Assets/Scenes/Room.unity` - scena principala: camera goala + fiecare obiect ca instanta separata a unui model din `Models/`, pus dupa `layout.json`, rig-ul cu maini pe pozitia de start, inelul de carduri (meniul Storypinner > Build Room Scene)
  - `Assets/Graybox/Cards/` - cardurile si interactiunea: `CardBurst.cs` (inelul, clap, flick, pumn, prindere), `PinchRay.cs` (raza si pinch-ul din articulatiile degetelor), `BoardPanel.cs`, `HandBar.cs`, `CardDetails.cs`
  - `Assets/Graybox/Intro/` - pornirea (`SpawnIntro.cs`, "Nod to load in"), `HeadTracking.cs` (pozitia capului citita direct pe Quest), `QuestPerf.cs`, `SimulatorSwitch.cs`
  - `Assets/Graybox/Rendering/` - ceata volumetrica cu razele lunii (oprita pe Quest)
  - `Assets/Graybox/Editor/QuestBuild.cs` - face APK-ul (`-executeMethod Storypinner.EditorTools.QuestBuild.Build`); `StripSimulator.cs` scoate XR Device Simulator din build
  - `Assets/Scenes/Graybox.unity` - aceeasi camera, dintr-un singur FBX (Storypinner > Build Graybox Scene)
  - `Assets/Graybox/` - camera exportata din Blender (`Graybox.fbx`), modelele separate cu pivotul in origine (`Models/`: carduri, raft, carte, dropdown, bule de taguri, butonul +, fir, mobila), materialele URP si scriptul care face scena (meniul Storypinner > Build Graybox Scene)
- `Blender/graybox.py` - camera, doar cutii, cilindri, conuri si sfere la scara reala; `blender -b -P Blender/graybox.py` reface `graybox.blend` (tot + modelele pe un rand), `room.blend` (camera mobilata cu instante ale modelelor), `Graybox.fbx`, `Models/`, `RoomShell.fbx` si `layout.json`
- `docs/` - storyboard-ul si sursa documentului de la Tema 5
- serverul de pe PC (Node) se bazeaza pe hub-ul meu Soft Shape: fisiere, indexare CLIP, taguri JoyTag/WD14, apeluri catre model

## Progres saptamanal

### Saptamana 1

- Ideea si documentul de state of the art
- Repo-ul

### Saptamana 2

- Tema 5: user story map (creator, participant la studiu, cercetator), 3 journey maps, storyboard de 11 cadre, planul de asset-uri
- Planul camerei la scara si graybox-ul ei in Blender (camera 4.0 x 3.2 x 2.6 m la inceput, mobila, raftul cu sertare, carduri A5 si imagine, firele, 3 drumuri, dropdown-ul, tagurile si butonul +, cartea), importat intr-o scena Unity

### Saptamana 3

- Camera refacuta mult mai mare (8.0 x 6.5 x 3.4 m), tot din forme simple, cu tema night mode intunecata: pereti si mobila in albastru inchis, fereastra deschisa spre un cer cu luna si stele, perdele, covor, canapea cu masuta si lumanare, monitor, lampa pe birou, veioza, raft cu carti, plante, o ghirlanda de luminite si benzi LED albastre (sub tavan, sub pat, sub canapea, in spatele monitorului)
- In Unity: materiale cu emisie (cardurile, firele cyan, luna, luminitele), lumina lunii care intra pe fereastra, lampi calde, o lumina cyan pe peretele cu lantul de scene, ambient si ceata albastra, bloom (volumul `Assets/Graybox/NightVolume.asset`)
- Capturi in `docs/screenshots`

### Saptamana 4

- Camera transformata intr-un spatiu urias si gol (36 x 30 x 12 m), aproape negru, in care peretii nu se mai vad: se pierd in ceata. Raman fereastra foarte mare (10 x 6 m) cu luna, stelele si razele lunii prin ceata, biroul cu scaunul, monitorul si lampa, raftul cu fisiere langa birou, perdelele, covorul si ghirlanda de luminite. Pozitia de start e pe covor, la 4 m de fereastra, cu fata spre ea
- Scoase: patul, dulapul, canapeaua cu masuta, noptiera cu veioza, raftul cu carti, plantele, lampa din tavan, usa, plintele, benzile LED si toate cardurile de pe pereti (lantul de scene, drumurile, dropdown-ul, imaginile cu tagurile si butonul +)
- Ceata mai intunecata, ca spatiul sa se piarda in negru, iar raza lunii cade pe podea intre fereastra si covor
- Pornirea: ecran negru cu "Nod to load in"; dai din cap si ecranul se stinge incet (2.5 s), iar camera apare in fata ferestrei, cu fata spre ea, indiferent unde stai in camera ta. Merge doar din casti, fara controllere sau maini (in editor si cu Space / Enter). Scriptul e `Assets/Graybox/Intro/SpawnIntro.cs`, pus in scena de builder

### Saptamana 5

- Camera si mai mare (40 x 80 x 14 m), tot graybox din forme simple; langa tine raman doar biroul, scaunul, raftul cu fise, cartea si cateva carduri
- Hand tracking in loc de controllere: raza proprie pornita din degetul aratator, pinch citit din articulatiile degetelor, flick, clap, prindere si marire cu doua maini
- Inelul de carduri: biblioteca de pe PC si board-urile de pe Pinterest, live, prin serverul Soft Shape; cardurile lasate in aer se salveaza; detalii si salvare pe board
- APK pe Quest 2, conectat la PC prin Tailscale: pozitia capului citita direct, simulatorul scos din build (le lua mainile), flick-uri si pinch-uri accidentale reduse, imagini cu mipmaps si rezolutie mai mare, pumn dupa flick = undo
- Prezentarea partiala in `docs/Storypinner_v5.pptx`
