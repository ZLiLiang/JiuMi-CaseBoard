# JiuMi-CaseBoard

**Offline-first HR Case Management & Chat Screenshot OCR Workbench** (`.NET 10` + `React 19 + TypeScript + Tailwind CSS v4`).  
100% air-gapped capable — zero LLM dependencies, zero external API calls at runtime, commercially permissive licenses only (`MIT` / `Apache-2.0` / `BSD` / `SIL OFL`).

## Core Capabilities

- **Overview Dashboard**: 4 KPI cards (Active Cases, 7-Day Urgent Deadlines, Closed This Year, Total Active Estimated Severance Exposure), interactive 5-stage horizontal distribution bar filtering, red deadline countdown badges, quick links to Timeline & Side-by-Side OCR PDF, and `Editor`-only confirmation-guarded **Reset Demo Data** / **Clear All Data** controls.
- **New Case & Employee Intake**: Sequential `YYYY-ER-NNN` case numbering with drag-and-drop immutable evidence & chat screenshot ingestion.
- **Case Workspace**: 5-stage lifecycle switcher (`Intake`, `Investigation`, `Negotiation`, `Arbitration`, `Closed`), evidence-linked chronological timeline, read-only SHA-256-verified archive with inline image/PDF/DOCX preview, embedded configurable `N / N+1 / 2N / Custom` severance calculator with snapshot backfill, and one-click full-case ZIP export.
- **Offline Chat Screenshot OCR Workbench**: Pure-CPU `RapidOcrNet` (Chinese + English PP-OCRv5 ONNX) with deterministic bubble clustering, X-axis speaker inference, cross-screenshot keyword search, click-to-highlight red bounding-box sync, inline human correction with `IsHumanEdited` locking, drag-to-reorder screenshots, and bilingual Side-by-Side Evidence PDF & Word (`.docx`) exports.
- **Instant Bilingual UI (`zh` / `en`) & Role-Based Access**: HttpOnly cookie auth with `Editor` and `Viewer` roles.

## Built-In Demo Accounts & Anonymized Seed Data

On first launch against an empty database (`DemoSeed:AutoSeedOnEmpty = true`), JiuMi-CaseBoard automatically seeds **4 fully anonymized synthetic cases** (`Investigation`, `Negotiation`, `Arbitration`, `Closed`, including 2 urgent deadlines within 7 days) and **3 procedurally generated mock WeChat conversation PNGs** with verified SHA-256 hashes and pre-indexed OCR messages.

| Username | Password | Role | Capabilities |
|---|---|---|---|
| `hr` | `hr123` | `Editor` | Full create/edit, stage transitions, uploads, OCR edits, severance defaults, Reset/Clear demo data |
| `viewer` | `viewer123` | `Viewer` | Read-only browsing, search, red-box inspection, and PDF/DOCX/ZIP exports |

## Quick Start

### 1. Single-Container Docker (Recommended)

```bash
docker build -t jiumi-caseboard:latest .
docker run -d --name jiumi-caseboard \
  -p 8080:8080 \
  -v jiumi_data:/app/data \
  -v jiumi_evidence:/app/evidence \
  jiumi-caseboard:latest
```

Open `http://localhost:8080` and sign in with `hr` / `hr123` or `viewer` / `viewer123`.

### 2. Local Development (Two Terminals)

```bash
# Terminal 1: .NET 10 Backend API (http://localhost:5080)
dotnet run --project src/JiuMiCaseBoard.Api

# Terminal 2: Vite React Dev Server (http://localhost:5173, proxies /api -> 5080)
cd frontend && npm ci && npm run dev
```

### 3. Single-Process Production Build (Without Docker)

```bash
cd frontend && npm ci && npm run build
cd ..
dotnet publish src/JiuMiCaseBoard.Api/JiuMiCaseBoard.Api.csproj -c Release -o ./publish
ASPNETCORE_URLS=http://+:8080 dotnet ./publish/JiuMiCaseBoard.Api.dll
```

## Database Configuration (SQLite WAL vs. SQL Server)

SQLite with WAL mode is enabled by default. To switch to SQL Server without schema rewrites, set environment variables (or update `appsettings.json`):

```bash
Database__Provider=SqlServer
Database__ConnectionString="Server=your-sql-host;Database=JiuMiCaseBoard;User Id=sa;Password=YourStrongPassword;TrustServerCertificate=True;"
```

## Verification & Tests

```bash
# Backend integration & unit tests (includes RapidOcrNet offline Chinese OCR smoke test)
dotnet test

# Frontend unit & workflow tests + TypeScript/Vite production build
cd frontend && npm test && npm run build
```
