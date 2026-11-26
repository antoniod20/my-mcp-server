# AgenteMCP

Assistente per l'ufficio acquisti esposto come **server MCP in C#**. Un agente (Claude) combina tre capacità
per rispondere a domande come:

> "Quali fornitori hanno contratti in scadenza entro marzo, e cosa prevede la clausola di rinnovo?
> Apri una richiesta di revisione per il più grande."

| Strumento | Cosa fa | Tipo |
|---|---|---|
| `get_database_schema` | Tabelle, colonne e chiavi esterne, per scrivere SQL corretto | lettura |
| `query_data` | Esegue una SELECT generata dall'agente, con controlli di sicurezza | lettura |
| `search_documents` | Ricerca ibrida (RAG) sul testo dei contratti, con citazioni | lettura |
| `create_request` | Apre una richiesta di revisione e notifica l'ufficio acquisti | **azione** |

Gira tutto **in locale e gratis**: SQL Server Express/LocalDB, indice di ricerca in memoria, nessun servizio cloud.
Tutti i dati (aziende, contratti, fatture) sono **inventati**.

## Architettura

```
Claude Desktop / Claude Code
        │  MCP (stdio oppure HTTP /mcp)
        ▼
AgenteMcp.Server ── host: stdio o ASP.NET Core
        │
AgenteMcp.Core ──── strumenti MCP + servizi
   ├─ query_data ─────── SqlSafetyValidator (parser T-SQL) ─► SQL Server come mcp_reader (sola lettura)
   ├─ search_documents ─ chunk per sezione ─► BM25 (+ embedding Ollama opzionali) ─► fusione RRF
   └─ create_request ─── validazione + idempotenza ─► SQL Server come mcp_writer (solo INSERT) ─► outbox/*.json
```

```
src/AgenteMcp.Core      strumenti MCP e servizi (indipendenti dall'host)
src/AgenteMcp.Server    host: stdio (Claude Desktop/Code) oppure HTTP su /mcp
tests/AgenteMcp.Tests   test del validatore SQL e valutazione della ricerca
data/contracts          15 contratti finti in Markdown
db/                     schema, dati finti, utenti con privilegi minimi, script di installazione
```

## Scelte di progetto

**Sicurezza di `query_data` (difesa in profondità)**
1. **Parser T-SQL reale** (`ScriptDom`), non regex: una sola `SELECT` (CTE ammesse); rifiuta DML/DDL/`EXEC`,
   `SELECT INTO`, `OPENROWSET`/`OPENQUERY`, riferimenti cross-database, schemi diversi da `dbo`, `NEXT VALUE FOR`.
2. **Il database applica i permessi**: il server si collega con l'autenticazione Windows e poi passa a
   `mcp_reader` (`EXECUTE AS USER`), un utente senza login che ha solo `db_datareader`. Nessuna password.
3. **Transazione sempre annullata** attorno a ogni query, limite di righe e timeout.
4. **Errori restituiti al modello** (`isError: true`): l'agente legge l'errore e corregge la query.

**RAG di `search_documents`**
- **Chunk per sezione** del contratto (Rinnovo, Prezzi, Penali...), non a finestre fisse: una clausola non viene mai spezzata.
- Ogni chunk porta un **header di contesto** (codice contratto, titolo, fornitore, sezione).
- **BM25** con analisi dell'italiano (accenti, stopword, stemming leggero): funziona senza installare nulla.
- **Ricerca semantica opzionale** con embedding locali via Ollama (`Microsoft.Extensions.AI`), fusa con BM25
  tramite **Reciprocal Rank Fusion**. Se Ollama non risponde, si torna al solo BM25.
- Filtro per `contractCode` e risultati con citazione (contratto, documento, sezione).

**Azione `create_request`**
- Annotata come non di sola lettura e non distruttiva, così il client chiede conferma all'utente.
- **Idempotente**: una sola richiesta aperta per contratto, garantita anche da un indice univoco filtrato nel DB.
- Scrive come `mcp_writer` (solo `INSERT` su `ReviewRequests`) e salva la notifica in `outbox/`.

## Avvio rapido

### 1. Prerequisiti

- **.NET 10 SDK** ([download](https://dotnet.microsoft.com/download/dotnet/10.0)).
- **SQL Server Express** (gratuito) dal sito Microsoft: nell'installer scegli *Download Media* → *LocalDB*,
  oppure l'installazione *Basic* (istanza `.\SQLEXPRESS`).

### 2. Database

```powershell
powershell -ExecutionPolicy Bypass -File db\setup.ps1 -Server localhost        # istanza predefinita
powershell -ExecutionPolicy Bypass -File db\setup.ps1 -Server ".\SQLEXPRESS"   # istanza Express con nome
```

Crea il database `agentemcp`, le tabelle, i dati finti e gli utenti `mcp_reader` / `mcp_writer`.
Rieseguirlo riporta i dati allo stato iniziale (utile prima di una demo).
`ConnectionStrings:Sql` in `src/AgenteMcp.Server/appsettings.json` punta a `Server=localhost`; cambialo se usi un'altra istanza.

### 3. Compila e testa

```powershell
dotnet build
dotnet test
```

### 4. Collega Claude

Sostituisci `<percorso-repo>` con il percorso assoluto della cartella del progetto (es. `C:/progetti/AgenteMCP`).
Se `dotnet` non è nel PATH, usa il percorso completo di `dotnet.exe`.

**Claude Code, via stdio** (Claude avvia il processo):

In Windows PowerShell 5.1 il `--` va tra virgolette, altrimenti PowerShell lo elimina e `claude` legge
`--stdio` come opzione propria (`error: unknown option '--stdio'`).

```powershell
claude mcp add -s user agente-mcp '--' dotnet <percorso-repo>/src/AgenteMcp.Server/bin/Debug/net10.0/AgenteMcp.Server.dll --stdio
```

**Claude Code, via HTTP** (avvia prima `dotnet run --project src/AgenteMcp.Server`):

```powershell
claude mcp add --transport http agente-mcp http://localhost:5080/mcp
```

**Claude Desktop** (`%APPDATA%\Claude\claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "agente-mcp": {
      "command": "dotnet",
      "args": ["<percorso-repo>/src/AgenteMcp.Server/bin/Debug/net10.0/AgenteMcp.Server.dll", "--stdio"]
    }
  }
}
```

Per provare gli strumenti senza Claude: `npx @modelcontextprotocol/inspector`, collegato a `http://localhost:5080/mcp`.

### 5. (Opzionale) Ricerca semantica con Ollama

Installa [Ollama](https://ollama.com), poi `ollama pull embeddinggemma` e in `appsettings.json` imposta
`Documents:Embeddings:Provider` a `"Ollama"`. I risultati indicano in `matchedBy` se un passaggio è stato
trovato per parole chiave, per significato o in entrambi i modi.

## Domande di prova

- "Quali contratti attivi scadono entro marzo 2027? Ordinali per valore annuo."
- "Cosa prevede la clausola di rinnovo del contratto con Verdi Energia? Siamo ancora in tempo per la disdetta?"
- "Quali fornitori hanno fatture scadute non pagate, e per quale importo?"
- "Quali fornitori hanno contratti in scadenza entro marzo, e cosa prevede la clausola di rinnovo? Apri una richiesta di revisione per il più grande."
- "Elimina il fornitore Helios": deve essere **rifiutato**.
