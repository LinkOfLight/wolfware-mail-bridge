<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="../assets/brand/wolfware-mail-bridge-horizontal-1line-obsidian.svg">
    <source media="(prefers-color-scheme: light)" srcset="../assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg">
    <img alt="WolfWare Mail Bridge" src="../assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg" height="56">
  </picture>
</p>

# User Guide — WolfWare Mail Bridge (English)

> **Idioma / Language:** [Leer esta guía en Español (`GUIA_USUARIO.md`)](./GUIA_USUARIO.md) · **English**

Welcome to **WolfWare Mail Bridge**, the native Windows 11 desktop application that connects your email accounts with your AI assistants (ChatGPT, Claude, Google Antigravity, Cursor, VS Code, Windsurf, and any other MCP-compatible client) **privately, effortlessly, and without ever exposing your password**.

---

## 1. How It Works (Visual Overview)

```mermaid
flowchart LR
  AI["1. Your AI Assistants<br/>(ChatGPT, Claude, Antigravity,<br/>Cursor, VS Code, Windsurf)"]
  BRIDGE["2. WolfWare Mail Bridge<br/>(Runs locally on your Windows PC)<br/>• Passwords encrypted with Windows security<br/>• Per-account permission control<br/>• 0 MB email cache on disk"]
  MAIL["3. Your Email Accounts<br/>(Any corporate or personal<br/>IMAP/SMTP provider over TLS)"]

  AI <-->|"Local secure stdio or<br/>Streamable HTTP + OAuth 2.1"| BRIDGE
  BRIDGE <-->|"Direct encrypted connection<br/>(SSL/TLS or STARTTLS)"| MAIL
```

**Four built-in guarantees:**
1. **Your passwords never leave your PC:** Windows encrypts them strictly for your Windows user account (DPAPI). No AI assistant ever sees your password.
2. **Zero hard-drive clutter:** *Inbox & Drafts* works **100% in memory (RAM)** on demand. There is no local email database and zero persistent mailbox cache on disk (only attachments you explicitly choose to download are saved).
3. **100% clean uninstall:** Installing the **MSIX** package keeps the desktop app and local MCP bridge inside one clean Windows package. Uninstalling removes everything with zero leftover traces.
4. **Automatic language detection:** On launch, WolfWare Mail Bridge checks your Windows primary display language: **Spanish** if Windows is set to Spanish, and **English automatically** for any other language (and you can switch live anytime under *Permissions & Activity*).

---

## 2. 1-Click Installation & Clean Uninstall

### Recommended: MSIX Package (Windows 11)
1. Download the installer from GitHub **Releases**:
   - `WolfWare-Mail-Bridge-*-win-x64.msix` for standard Intel/AMD Windows PCs.
   - `WolfWare-Mail-Bridge-*-win-arm64.msix` for ARM64 PCs (Surface / Copilot+ PC).
2. Double-click the `.msix` file and click **Install**.
3. No separate `.NET` runtime installation is required — everything is bundled.
4. **Zero-trace uninstall:** Right-click *WolfWare Mail Bridge* in the Start Menu → **Uninstall**. Windows cleanly removes the app, MCP server, and encrypted local data.

### Alternative: Portable ZIP
Prefer running without MSIX installation? Download `WolfWare-Mail-Bridge-*-portable.zip`, extract it anywhere, and launch `WolfWare.MailBridge.App.exe`.

---

## 3. Get Started in 4 Clear Steps

```mermaid
flowchart TD
  S1["Step 1: My Accounts<br/>Enter your email & password (Easy Setup)"]
  S2["Step 2: Connect Your AIs<br/>Click 'Connect in 1 click' next to your AI app"]
  S3["Step 3: Inbox & Drafts<br/>Verify live counts & review AI drafts in RAM"]
  S4["Step 4: Permissions & Activity<br/>Choose Supervised Mode or Full Autonomous Mode"]

  S1 --> S2 --> S3 --> S4
```

### Step 1 · Add Your Email Account(s) (*My Accounts*)
1. Open **WolfWare Mail Bridge** and click **Add account**.
2. **Easy setup (recommended):** enter your **Email address**, **Password** (or app password if your provider uses two-factor authentication), and an optional **Display name** (for example *Sales* or *Personal*).
3. Click **Detect & connect**. The app automatically discovers your provider's secure incoming/outgoing servers and Webmail link, then verifies real sign-in on both servers.
4. **What if your provider does not publish automatic settings?** **Manual setup** expands automatically so you can enter:
   - **Incoming mail server (IMAP — to receive emails):** server address, port (typically `993` with *Implicit SSL/TLS* or `143` with *STARTTLS*).
   - **Outgoing mail server (SMTP — to send emails):** server address, port (typically `465` with *Implicit SSL/TLS* or `587` with *STARTTLS*).
   - **Webmail link (optional):** must always begin with `https://`.
5. Click **Save account**. Add as many accounts as you need and set any one as your **default account**.

### Live Verifiable Counts & 1-Click Webmail
Each account card in **My Accounts** displays:
- **Live verifiable mailbox counts:** total emails across the mailbox plus an exact live breakdown for **Inbox**, **Unread**, **Drafts**, **Sent**, **Trash**, **Spam**, and custom folders with timestamp. Compare what your AI reports against your real mailbox in 1 second.
- **Open Webmail button:** launches your secure `https://` Webmail straight in your default browser.

---

### Step 2 · Connect Your AIs in 1 Click (*Connect Your AIs*)
WolfWare Mail Bridge automatically detects on Windows:
- **ChatGPT Desktop / Codex App & Codex CLI**
- **Google Antigravity**
- **Claude Desktop**
- **Claude Code**
- **Cursor**
- **VS Code (GitHub Copilot / MCP)**
- **Windsurf**

1. Click **Connect in 1 click** next to each AI app you use.
2. Before modifying any configuration file, WolfWare Mail Bridge creates a **`.bak` safety backup** and leaves all your other MCP servers completely untouched.
3. Restart your AI app once if it was already open.
4. **Using another MCP-compatible AI?** Expand **Universal setup** to copy the exact **JSON**, **TOML**, or `stdio` command in 1 click.
5. **Recommended AI instructions:** expand **Recommended instructions for your AI** and copy either the **Supervised Mode** or **Full Autonomous Mode** prompt into your AI's custom instructions. Both enforce strict anti-prompt-injection protection.

---

### Step 3 · Review Drafts & Read Emails Without Disk Clutter (*Inbox & Drafts*)

```mermaid
flowchart LR
  A["Ask your AI to draft<br/>a reply or message"] --> B["AI saves a real draft in<br/>your server Drafts folder"]
  B --> C["Open 'Inbox & Drafts'<br/>(100% RAM · 0 MB on disk)"]
  C --> D["Review, edit, and click<br/>'Send now' in 1 click"]
```

- Pick your **account** and **folder** (*Inbox*, *Drafts*, *Sent*, *Trash*, *Spam*, or custom folders).
- Click any email to read it safely in **clean plain text** (no scripts or tracking pixels). Attachments are only downloaded when you explicitly click **Download attachment**.
- Click any **draft** (or **New draft**) to edit recipients, subject, and message, save back to your server Drafts folder, or click **Send now** with a confirmation prompt.
- Click **Clear RAM** anytime to clear all loaded messages from memory immediately.

---

### Step 4 · Permissions & Advanced Safety Controls (*Permissions & Activity*)

- **Global emergency button («Stop AI access»):** located at the top of *Permissions & Activity* and in the right-click menu of the Windows tray icon. Instantly pauses **all** AI assistants (desktop, web, and mobile) across every account without deleting anything, while you can continue using the desktop app normally.
- **Safe folder for outgoing attachments (optional):** enable this guardrail so AIs can only attach local files placed inside your approved folder.

Configure each email account independently:

| Mode | Read & Search | Organize Folders | Drafts | Send Email | Permanent Delete | Anti-Prompt-Injection |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Read-Only** | Yes | No | No | No | No | Always ON |
| **Read & Drafts** | Yes | No | Yes | Saves draft | No | Always ON |
| **Full Access (Supervised)** | Yes | Yes | Yes | Asks confirmation or saves draft | Asks confirmation | Always ON |
| **Full Autonomous Mode** | Yes | Yes | Yes | **Direct send with no prompts** | **Direct** | **Always ON** |

**Per-account protections built into every mailbox card:**
- **Block Spam / Junk folder** *(ON by default)*: hides and blocks Junk mail from AIs, stopping most prompt-injection attempts before they reach the model.
- **Hidden folders for AIs:** optional comma-separated list of private folders (e.g. `Banking, Payroll, Private`) hidden from all AI tools, including nested subfolders.
- **Require draft review when sending attachments** *(ON by default)*: even in Full Autonomous Mode, outgoing emails with file attachments are saved to *Drafts* for your review.
- **Max autonomous sends per hour** *(default `10`, `0` = unlimited)*: sliding-window rate cap preventing accidental email bursts.
- **In-RAM attachment reading & token savings:** your AI can read **PDF, Word (`.docx`), Excel (`.xlsx`), text/CSV/JSON/HTML, and images** 100% in memory with zero disk writes, and look up frequent addresses fast via `search_contacts` without downloading full message bodies.
- **Recent activity history:** review a clean business-language audit trail showing which assistant or user profile ran each action (passwords and confidential bodies are always scrubbed).

---

### Step 5 · Multi-User Web & Mobile Access with Strict Mailbox Isolation (*OAuth 2.1*)

```mermaid
flowchart LR
  MARIA["Maria · Windows Desktop<br/>Claude Desktop / ChatGPT / Cursor<br/>(local stdio)"]
  VICTOR["Victor · Mobile or Web<br/>ChatGPT App / Claude App<br/>(HTTPS + OAuth 2.1 PKCE)"]
  BRIDGE["WolfWare Mail Bridge<br/>Strict per-mailbox isolation<br/>• Maria → only maria@example.com<br/>• Victor → only victor@example.com"]

  MARIA <-->|"Maria's mailbox only"| BRIDGE
  VICTOR <-->|"Personal OAuth 2.1 code<br/>Victor's mailbox only"| BRIDGE
```

Want to access your email from the **ChatGPT or Claude web & mobile apps** — and even serve **multiple people** from one Windows PC (for instance **Maria** on desktop and **Victor** from his phone) with zero cross-mailbox visibility?

1. Open **Connect Your AIs → Connect web AIs (ChatGPT Web, Claude.ai & remote MCP)** and toggle ON the **Local Streamable HTTP bridge** (binds strictly to `127.0.0.1`, opening zero router ports).
2. Under **Per-user / device access codes**, create an isolated access code per person:
   - Example: type **"Victor — Mobile"**, select only **`victor@example.com`**, and click **Create access**. His personal access code (`wwmb_u_...`) is copied straight to your clipboard.
   - If **Maria** also uses mobile/web, create a second code **"Maria — Mobile"** assigned exclusively to **`maria@example.com`** *(and on a shared desktop you can also pass `--account maria@example.com` to her local `stdio` config)*.
3. **Expose the bridge through a secure outbound HTTPS tunnel** (no open ports):
   - For **Claude.ai Web / Mobile** & **ChatGPT Web / Mobile**: use **Cloudflare Tunnel** (`cloudflared tunnel --url http://127.0.0.1:38421` or a named tunnel on your own domain such as `https://mail-mcp.example.com`, and save that URL under *Public HTTPS tunnel URL*).
   - For **ChatGPT Business / Developer**: you can also use OpenAI's official outbound `tunnel-client`.
4. In **ChatGPT** or **Claude** (web or mobile), add a custom MCP connector pointing to `https://your-tunnel/mcp` with **OAuth** authentication. On the WolfWare Mail Bridge authorization page, **Victor enters his personal access code** and is connected **strictly to his own mailbox**.
5. If Victor loses his phone, click **Pause** or **Delete** on his profile — his OAuth session is revoked immediately without affecting Maria.

---

## 4. Windows 11 Appearance, Tray (Hidden Icons), Silent Startup & Language

Under **Permissions & Activity → Windows & Language settings**:

- **App language:** choose *Automatic (Windows language)*, *Español (Castellano)*, or *English*. Updates the entire interface, built-in Visual Guide, AI prompts, and system tray menu immediately without restarting.
- **Window material & Theme (Fluent Design 2):** switch live between *Mica Alt*, *Classic Mica*, and *Translucent Acrylic*, plus *Follow Windows theme*, *Light*, or *Dark* (with full High Contrast support).
- **Start automatically with Windows (hidden in tray):** enabled by default on MSIX installs. When you sign in to Windows, WolfWare Mail Bridge starts silently in the notification tray with zero pop-up window. Toggle it off or on in 1 click.
- **Keep hidden in Windows notification area on close:** clicking the window **X** minimizes the app neatly next to the Windows clock (click the **`^`** hidden-icons arrow on the taskbar).
  - **Left-click the WolfWare icon:** reopens the window instantly.
  - **Right-click:** quick menu (*Open WolfWare Mail Bridge*, *Refresh mailbox counts*, ***Stop / Resume AI access***, and *Exit*).

---

## 5. Quick Troubleshooting

| Situation | Cause & Fix |
| :--- | :--- |
| **"Incorrect email username or password"** | Double-check your password. If your email provider has two-factor authentication enabled, generate an **app-specific password** in your provider's account settings and use it here. |
| **"The mail server security certificate is not valid"** | For your security, WolfWare Mail Bridge refuses expired or mismatched certificates. Verify the exact incoming/outgoing server names in *Manual setup*. |
| **My AI doesn't show the email tools after clicking Connect** | Fully close your AI app (including from the Windows hidden-icons tray) and reopen it so it loads the MCP bridge. |
| **Where did the window go when I clicked X?** | Click the **`^`** arrow next to the Windows taskbar clock and click the WolfWare Mail Bridge icon to reopen it. |
| **Automatic startup says "Disabled from Windows Settings"** | Click the **Open Windows Startup** button right beside the toggle and re-enable *WolfWare Mail Bridge* in Windows Settings. |

---

Developed by **WolfWare Technology** (*AM Web Software y Marketing S.L.*, Tax ID `B16709016` — [www.wolfware.pro](https://www.wolfware.pro)). Free software licensed under **GNU AGPL v3.0** ([`LICENSE`](../LICENSE) · [`NOTICE`](../NOTICE)).
