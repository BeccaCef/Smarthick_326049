# AI Chat Tool – Documentazione tecnica

## Indice

1. [Panoramica](#panoramica)
2. [Architettura](#architettura)
3. [Come funziona a runtime](#come-funziona-a-runtime)
4. [File coinvolti](#file-coinvolti)
5. [Installazione su un altro progetto](#installazione-su-un-altro-progetto)

---

## Panoramica

Il tool AI Chat integra **OpenAI Responses API** (`gpt-4.1-mini` default, configurabile) direttamente in una schermata HMI FTOptix. L'operatore può digitare una domanda, ricevere una risposta in streaming parola per parola, e mantenere il contesto della conversazione tramite `previous_response_id`.

Funzionalità principali:
- Chat con **bolle dinamiche** create a runtime (utente = destra, AI = sinistra)
- **Streaming** della risposta AI (animazione word-by-word)
- **Rilevamento offline** automatico con pannello sostitutivo
- **Vector Store** opzionale per file search (documenti tecnici)
- **Istruzioni personalizzabili** per ruolo e dominio del bot
- Sessione multi-utente: ogni client ha la propria cronologia (`session-level NetLogic`)

---

## Architettura

```
┌─────────────────────────────────────────────────────────┐
│  Schermata AI_320 (UI/Screens/GeneralSettings/AI_320)   │
│                                                         │
│  ChatScrollView                                         │
│  └── MessagesContainer (ColumnLayout, ContentAlignment:Bottom)
│       └── ChatBubble_0  ← create a runtime             │
│       └── ChatBubble_1                                  │
│       └── ...                                           │
│                                                         │
│  TextBox ──[Send]──► JsonDecodeLogic (session NetLogic) │
└─────────────────────────────────────────────────────────┘
         │ bridge variables (model-level)
         ▼
┌──────────────────────────────────────────────────────────┐
│  ChatCompletitionPOST (model NetLogic)                   │
│  - APIUrl, ChatGPT Token, ContentType                    │
│  - IsOffline, PendingResponse (bridge)                   │
│  - Periodic connectivity check (30s)                     │
│  └── RESTApiClient.Post(url, body, token, contentType)   │
└──────────────────────────────────────────────────────────┘
         │ HTTPS
         ▼
  OpenAI Responses API (https://api.openai.com/v1/responses)
```

### Separazione session / model

FTOptix distingue NetLogic a livello di **sessione** (un'istanza per client connesso) e **modello** (una sola istanza condivisa).

| Componente | Livello | Ruolo |
|---|---|---|
| `JsonDecodeLogic` | Session | Legge TextBox, crea bolle, decodifica JSON, streaming |
| `ChatCompletitionPOST` | Model | Chiama REST API, controlla connettività, espone bridge |

La comunicazione avviene tramite **bridge variables** create dinamicamente da `ChatCompletitionPOST.Start()` come figli del nodo NetLogic (accessibili da `Project.Current`).

---

## Come funziona a runtime

### 1. Avvio sessione (`JsonDecodeLogic.Start`)

- Inizializza `_bubbleSequence = 0`
- Scrive nelle bridge variables i valori della sessione (Model, Instructions, VectorStoreId, ecc.)
- Avvia `WatchTextBoxState` (LongRunningTask a 150ms): monitora il testo nella TextBox, rileva go-online/go-offline, consuma `PendingResponse`

### 2. Invio messaggio (`SendMessage`)

1. Preleva il testo dalla TextBox
2. Crea una bolla utente (destra) via `AddChatBubble(text, isUser: true)`
3. Svuota la TextBox
4. Costruisce il corpo JSON per Responses API (`BuildResponsesRequestBody`)
5. Chiama `RESTApiClient.Post(...)` in modo sincrono (blocca fino alla risposta)
6. Scrive la risposta JSON nella variabile `JSON` → innesca `JSONChanged` → `ProcessResponseMessage`

### 3. Ricezione risposta (`DoGetResponseMessage`)

1. Analizza il JSON (formato OpenAI Responses API)
2. Estrae `response_id` → aggiorna `PreviousResponseId` (mantiene contesto conversazione)
3. Crea una bolla AI (sinistra) vuota
4. Chiama `AppendAndStream(...)` per animare la risposta parola per parola

### 4. Creazione bolle (`AddChatBubble`)

```csharp
var slot = InformationModel.Make<ChatBubble>($"ChatBubble_{idx}");

// Spacer visibile = bolla a destra (utente), nascosto = sinistra (AI)
spacerVis.Value = new UAValue(isUser);

// Allineamento e colore specifici per tipo messaggio
haVar.Value     = new UAValue(isUser ? 2 : 0);           // Right / Left
fillColor.Value = new UAValue(isUser ? 0xFFDBEAFEu : 0xFFEEF2F7u);
widthVar.Value  = new UAValue(isUser ? 750.0f : 800.0f);

// Testo iniziale (può essere "" per AI, poi aggiornato dallo streaming)
textVar.Value   = new UAValue(new LocalizedText(text, ""));

container.Add(slot);  // trigger rendering FTOptix
```

### 5. Cancellazione cronologia (`ClearHistory`)

- Resetta `Message`, `JSON`, `PreviousResponseId`
- Chiama `ClearChatBubbles()`: elimina tutti i nodi `ChatBubble_N` dal container
- Resetta `_bubbleSequence = 0`

---

## File coinvolti

### File nuovi / fortemente modificati

| File | Tipo | Descrizione |
|---|---|---|
| `ProjectFiles/NetSolution/JsonDecodeLogic.cs` | C# NetLogic | Logica session: bolle, streaming, invio |
| `ProjectFiles/NetSolution/ChatCompletitionPOST.cs` | C# NetLogic | Logica model: REST API, connettività |
| `Nodes/UI/Widget/Widget.yaml` | YAML | Tipo custom `ChatBubble` aggiunto |
| `ProjectFiles/NetSolution/Private/UITypeDefinitions.cs` | C# auto-gen | Mapping tipo → classe C# |
| `ProjectFiles/NetSolution/Private/TypeConstants.cs` | C# auto-gen | NodeId costante per `ChatBubble` |
| `Nodes/UI/Screens/GeneralSettings/AI_320/AI_320.yaml` | YAML | Schermata AI: rimossi 20 BubbleSlot statici |

### Tipo custom `ChatBubble` (Widget.yaml)

```
ChatBubble  (Supertype: RowLayout, GUID: 0fa51ea1d68c4239a95822d6880d8bd7)
├── HorizontalAlignment  = Stretch (3)
├── TopMargin / BottomMargin  = 4.0
├── Spacer (Panel)
│   ├── HorizontalAlignment  = Stretch (3)
│   └── Visible  = false  ← impostato true per messaggi utente
└── Bubble (Rectangle)
    ├── HorizontalAlignment  = Left (0)  ← sovrascritto a runtime (0=AI, 2=User)
    ├── FillColor  = #eef2f7             ← sovrascritto a runtime
    ├── CornerRadius  = 14.0
    ├── Width  = 750.0                   ← sovrascritto a runtime
    └── BubbleLabel (Label)
        ├── Text (LocalizedText)         ← aggiornato a runtime + streaming
        ├── WordWrap  = true
        ├── HorizontalAlignment  = Stretch (3)
        ├── TextVerticalAlignment  = Center (1)
        ├── FontFamily  = "Roboto"
        ├── FontSize  = 28.0
        ├── LeftMargin / RightMargin / TopMargin  = 16.0
        └── BottomMargin  = 8.0  (ridotto per compensare descender Roboto)
```

### Struttura `MessagesContainer` (AI_320.yaml)

```yaml
MessagesContainer (ColumnLayout):
  HorizontalAlignment: Stretch (3)
  VerticalAlignment:   Stretch (3)
  ContentAlignment:    Bottom (2)   ← nuovi messaggi appaiono in basso
```

`ContentAlignment: Bottom` fa sì che le bolle si accumulino dal basso, come una chat moderna.

---

## Installazione su un altro progetto tramite FTOptix Studio

### Passo 1 – Importare il widget `ChatBubble`
Importare il tipo custom `ChatBubble` (presente nella cartella `Widget` del progetto sorgente) all'interno della cartella dei widget del nuovo progetto.

### Passo 2 – Importare la cartella `AI_320`
Importare l'intera cartella `AI_320` assicurandosi di posizionarla esattamente nel seguente percorso:
`UI/Screens/GeneralSettings`

Aggiornare stile trasparent della barra di immissione dati:
-colore sfondo dell'oggetto selezionato diventa trasparente
-colore input segnaposto diventa #afafaf
-Seleziona il colore diventa trasparente 

### Passo 3 – Configurare il Token API
Inserire la chiave di ChatGPT all'interno della variabile al percorso:
`UI/Screens/GeneralSettings/AI_320/ChatGPT APIs/ChatGPT Token`

> **Nota**: Come indicato nell'installazione via codice, non committare questa variabile in sistemi di versioning.

### Passo 4 – Ripristinare il collegamento del pulsante di invio
A causa dell'importazione, il link al metodo del pulsante potrebbe risultare *unresolved*.
- Navigare al percorso: 
  `UI/Screens/GeneralSettings/AI_320/AiPage/PageLayout/GridLayout/Rectangle/HorizontalLayout/Button`
- Rilinkare il metodo con il comando `Performrequest`, presente ed esposto dallo script al percorso:
  `UI/Screens/GeneralSettings/AI_320/ChatGPT APIs/ChatCompletitionPOST`

### Passo 5 – Aggiornare le liste di navigazione
- Aggiungere la nuova pagina alla lista presente in `Converters/PageIdList`.
- Aggiungere l'immagine relativa alla pagina al progetto e linkarla in `Converters/ImageRelatedToIdPage`.

### Passo 6 – Configurare l'accesso dal menu
Aggiungere un bottone al menu di navigazione principale dell'HMI per consentire l'accesso alla nuova pagina.

### Passo 7 – Controlla Instructions e VectorStoreId
Instructions e VectorStoreId devono essere riferiti alla macchina in oggetto
- Navigare al percorso:
`UI/Screens/GeneralSettings/AI_320/AiPage/PageLayout/ChatCompletition Response`
Popolare i campi Instructions e VectorStoreId coerentemente

### Passo 8 – Riavviare il progetto
Chiudere completamente il progetto e riaprirlo **prima di testarlo**. Questo passaggio è fondamentale per permettere a FTOptix Studio di reindicizzare correttamente tutti i riferimenti, i link e i tipi custom appena importati.


---

## Installazione su un altro progetto tramite codice

### Prerequisiti

- FTOptix Studio ≥ 1.7
- `RESTApiClient` già presente nel progetto (NetLogic con metodo `Post`)
- OpenAI API Key

### Passo 1 – Aggiungere il tipo `ChatBubble` a Widget.yaml

Inserire il blocco seguente in `Nodes/UI/Widget/Widget.yaml` **prima** della riga `- Name: Cefla_Popup` (o in qualsiasi posizione nell'array di tipi widget):

```yaml
- Name: ChatBubble
  Id: g=0fa51ea1d68c4239a95822d6880d8bd7
  Supertype: RowLayout
  ReferenceType: HasComponent
  Children:
  - Name: HorizontalAlignment
    Id: g=da20ac36ffd64fbaa9caaf0888b50876
    Type: BaseVariableType
    DataType: HorizontalAlignment
    ModellingRule: Optional
    Value: 3
  - Name: TopMargin
    Id: g=0ab6aedf20e2420cb3d84301a5b95239
    Type: BaseVariableType
    DataType: Size
    ModellingRule: Optional
    Value: 4.0
  - Name: BottomMargin
    Id: g=73a981519c6044b9911f3336be7c188e
    Type: BaseVariableType
    DataType: Size
    ModellingRule: Optional
    Value: 4.0
  - Name: Spacer
    Id: g=2109e281ea9448e9bff3cb4ac776ea18
    Type: Panel
    Children:
    - Name: HorizontalAlignment
      Id: g=8d00b8b3c2594addbf94efaaf70c788b
      Type: BaseVariableType
      DataType: HorizontalAlignment
      ModellingRule: Optional
      Value: 3
    - Name: Visible
      Id: g=84c44070b2414ecaae71f9f6b09c0bb8
      Type: BaseDataVariableType
      DataType: Boolean
      Value: false
  - Name: Bubble
    Id: g=ea6ffbbfc2f940f6a4100860c0cb29ab
    Type: Rectangle
    Children:
    - Name: HorizontalAlignment
      Id: g=5dae8624f13c48dd9360f5a24d363c96
      Type: BaseDataVariableType
      DataType: HorizontalAlignment
      Value: 0
    - Name: FillColor
      Id: g=bac79f2519914a7dabe681920476ac93
      Type: BaseDataVariableType
      DataType: Color
      Value: "#eef2f7"
    - Name: CornerRadius
      Id: g=8eea8062e2df4d08b2febb04d888ed7c
      Type: BaseDataVariableType
      DataType: Size
      ModellingRule: Optional
      Value: 14.0
    - Name: Width
      Id: g=6cbe8cbcf3cf4068b9b7890e764c1779
      Type: BaseDataVariableType
      DataType: Size
      Value: 750.0
    - Name: BubbleLabel
      Id: g=a04d32a22e4f464cbf8d25236d8a5ad6
      Type: Label
      Children:
      - Name: VerticalAlignment
        Id: g=88a8577dd7464f8bb337a51fdb82c77b
        Type: BaseVariableType
        DataType: VerticalAlignment
        ModellingRule: Optional
        Value: 1
      - Name: Text
        Id: g=3678fea562a9403987fb2b906f450dae
        Type: BaseDataVariableType
        DataType: LocalizedText
      - Name: WordWrap
        Id: g=5c5533e9622a443299911174fa80ca5f
        Type: BaseDataVariableType
        DataType: Boolean
        ModellingRule: Optional
        Value: true
      - Name: HorizontalAlignment
        Id: g=f5c9ff0733f94ff3b315c2c86d3ece5a
        Type: BaseVariableType
        DataType: HorizontalAlignment
        ModellingRule: Optional
        Value: 3
      - Name: TextVerticalAlignment
        Id: g=7602be657c98468ea33d55d3cec24d24
        Type: BaseVariableType
        DataType: TextVerticalAlignment
        ModellingRule: Optional
        Value: 1
      - Name: FontFamily
        Id: g=c8474d6cb21b49da931d534cb9c50501
        Type: BaseDataVariableType
        DataType: Font
        ModellingRule: Optional
        Value: "Roboto"
      - Name: FontSize
        Id: g=8ee6b2c82d8f43fb93a082ec2edaef12
        Type: BaseDataVariableType
        DataType: Float
        ModellingRule: Optional
        Value: 28.0
      - Name: LeftMargin
        Id: g=47c4900fc5994394a958dc5cdab4ca7a
        Type: BaseVariableType
        DataType: Size
        ModellingRule: Optional
        Value: 16.0
      - Name: RightMargin
        Id: g=191e6b7c9edb48838f60f98220d8f027
        Type: BaseVariableType
        DataType: Size
        ModellingRule: Optional
        Value: 16.0
      - Name: TopMargin
        Id: g=4e931091b70e4f66adfaf5f978122624
        Type: BaseVariableType
        DataType: Size
        ModellingRule: Optional
        Value: 16.0
      - Name: BottomMargin
        Id: g=ed1d2cdfd54c4cdea058c8d632809969
        Type: BaseVariableType
        DataType: Size
        ModellingRule: Optional
        Value: 8.0
```

> **Nota encoding**: Widget.yaml deve essere UTF-8 **senza BOM** con fine riga **CRLF**.  
> Usare PowerShell: `[System.IO.File]::WriteAllText(path, text, New-Object System.Text.UTF8Encoding($false))`

### Passo 2 – Registrare il tipo in `UITypeDefinitions.cs`

Aggiungere (il file è `AUTO-GENERATED`, ma questa riga va aggiunta manualmente insieme alle altre modifiche manuali del progetto):

```csharp
[MapType(NamespaceUri = "NomeProgetto", Guid = "0fa51ea1d68c4239a95822d6880d8bd7")]
public class ChatBubble : FTOptix.UI.RowLayout
{
}
```

Sostituire `NomeProgetto` con il `NamespaceUri` del progetto target (si trova in cima alle altre voci di `UITypeDefinitions.cs`).

### Passo 3 – Aggiungere la costante NodeId in `TypeConstants.cs`

```csharp
public static readonly NodeId ChatBubble = new NodeId(namespaceIndex, new Guid("0fa51ea1d68c4239a95822d6880d8bd7"));
```

### Passo 4 – Creare la schermata AI

Nella schermata target creare la struttura seguente (es. tramite FTOptix Studio o copiando il blocco da AI_320.yaml):

```
ChatScrollView (ScrollView)
└── MessagesContainer (ColumnLayout)
    - HorizontalAlignment: Stretch (3)
    - VerticalAlignment:   Stretch (3)
    - ContentAlignment:    Bottom  (2)
```

Aggiungere anche:
- Una `TextBox` per l'input utente
- Un pulsante `Send` collegato a `JsonDecodeLogic.SendMessage()`
- Un pulsante `Clear` collegato a `JsonDecodeLogic.ClearHistory()`
- (Opzionale) Un pannello `OfflinePanel` che si mostra quando `IsOffline = true`

### Passo 5 – Aggiungere i NetLogic

**`JsonDecodeLogic`** (session-level, agganciato alla schermata):

Variabili figlio richieste:
| Nome | Tipo |
|---|---|
| `Message` | String |
| `JSON` | String |
| `PreviousResponseId` | String |
| `Model` | String |
| `Instructions` | String |
| `VectorStoreId` | String |
| `RequestBody` | String |

Agganciare l'evento `JSONChanged` al metodo `ProcessResponseMessage`.

**`ChatCompletitionPOST`** (model-level, sotto `NetLogic/ChatGPT APIs/`):

Variabili figlio richieste:
| Nome | Tipo | Default |
|---|---|---|
| `APIUrl` | String | `https://api.openai.com/v1/responses` |
| `ContentType` | String | `application/json` |

Variabile separata (fratello di `ChatCompletitionPOST`):
| Nome | Tipo |
|---|---|
| `ChatGPT Token` | String |

Aggiornare in `JsonDecodeLogic.cs` i percorsi costanti:
```csharp
private const string SendButtonEnabledPath    = "UI/Screens/.../Button/Enabled";
private const string TextBoxRelativePath      = "GridLayout/.../TextBox";
private const string MessagesContainerRelativePath = "GridLayout/ChatScrollView/MessagesContainer";
private const string ModelBridgePath          = "NetLogic/ChatGPT APIs/ChatCompletitionPOST/";
```

### Passo 6 – Configurare il Token API

In FTOptix Studio, impostare la variabile `NetLogic/ChatGPT APIs/ChatGPT Token` con la propria OpenAI API Key. **Non committare questa variabile in sistemi di versioning.**

### Passo 7 – (Opzionale) Vector Store

Per abilitare la ricerca su documenti tecnici:
1. Creare un Vector Store su [platform.openai.com](https://platform.openai.com)
2. Caricare i PDF/file nel Vector Store
3. Inserire l'ID (`vs_xxxx`) nella variabile `VectorStoreId` della sessione

---

## Note tecniche

### Perché le variabili `Optional` senza `Value:` non funzionano a runtime

In FTOptix, quando si crea un'istanza con `InformationModel.Make<ChatBubble>()`, solo le variabili `Optional` **con** un `Value:` di default nel tipo vengono istanziate sull'oggetto risultante. Le variabili `Optional` senza `Value:` non vengono create → `GetVariable("X")` restituisce `null` → qualsiasi assegnazione a runtime viene silenziosa ignorata.

**Conseguenza**: tutte le proprietà stilistiche (FontFamily, FontSize, colori, margini, ecc.) che si vuole modificare istanza per istanza devono avere un `Value:` di default nel tipo YAML, oppure devono essere create manualmente con `InformationModel.MakeVariable()`.

### Perché `DataType: Font` non può avere `Value:` nelle definizioni di tipo

FTOptix non riesce a deserializzare un valore di default per variabili `DataType: Font` nei file di tipo (`Widget.yaml`). Il valore funziona correttamente nei file di istanza (schermate YAML). Come workaround, il font viene impostato nel tipo con `Value: "NomeFont"` — questo **funziona** perché FTOptix lo tratta come stringa durante il caricamento dell'istanza, ma **non** durante il caricamento del file di tipo.

Se appare l'errore `Unable to deserialize value for variable .../FontFamily`, rimuovere il `Value:` dalla definizione del tipo e impostare il font a runtime in C# con:
```csharp
var fontVar = bubbleLabel.GetVariable("FontFamily");
if (fontVar != null) fontVar.Value = new UAValue("NomeFont");
```

### `BottomMargin: 8` invece di 16

Il font Roboto (e varianti Mono) ha ~8px di **descender space** sotto la baseline a 28px. Con `TopMargin = BottomMargin = 16`, il testo appare visivamente più in alto nella bolla (più spazio sotto). Ridurre `BottomMargin` a 8 bilancia lo spazio visivo. Calibrare in base al font e alla dimensione usati.
