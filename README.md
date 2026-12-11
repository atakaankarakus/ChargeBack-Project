# ChargeBack Project

A .NET 8 prototype for triaging card-network chargeback disputes. Incoming
disputes are automatically bucketed into **Green / Red / Gray** zones based on
reason code, documentation completeness, and days left to respond; the
ambiguous "Gray" cases are handed off to an AI agent (Claude, Gemini, or Groq)
that reasons over mock case-history tools and returns a recommendation with
its chain of tool calls.

The same decision engine and shared data store are consumed by three separate
front ends, to show the same business logic working across different app
types.

## Project structure

| Project | Type | Purpose |
|---|---|---|
| `ChargebackCore` | Class library | Domain models, decision engine, AI agent providers, import/export, shared data access |
| `ChargebackService` | Worker Service | Watches for new incoming transactions and re-runs the decision engine |
| `ChargebackWeb` | Blazor Server | Web dashboard — transactions, decision history, user management, settings (role-based auth: Yönetici/Operatör) |
| `ChargebackUI` | WPF desktop app | Alternative desktop dashboard over the same shared data |
| `ChargebackCore.Tests` | xUnit | Unit tests for the decision engine |

All three apps read/write the same JSON-backed data store under
`%LocalAppData%\ChargebackPrototype\` — there's no real database yet, this is
a prototype.

## How a dispute gets decided

1. A transaction arrives with a reason code (`DecisionThresholds.cs` maps
   codes to Fraud / Evidence-driven / Investigation-required buckets).
2. `ChargebackDecisionEngine` checks the bucket against documentation status
   and remaining representment days to resolve it automatically (Green =
   in favor, Red = against) wherever the signal is strong enough.
3. Anything left unresolved falls into the **Gray** zone and is routed to an
   AI agent, which calls a small set of mock tools (dispute history, refund
   policy, delivery proof, category chargeback rate) and returns a reasoned
   `InFavor`/`Against` prediction.

## Running it

Requires the .NET 8 SDK.

```bash
dotnet build
dotnet test                       # runs ChargebackCore.Tests
dotnet run --project ChargebackWeb      # web dashboard, http://localhost:5211
dotnet run --project ChargebackService  # background decision worker
```

For the WPF app, open `ChargebackUI.csproj` on Windows and run/debug it
normally (`dotnet run` doesn't apply to WPF the same way).

On first run, `ChargebackWeb` seeds an `admin` user with a **randomly
generated password printed once to the console** — there's no fixed default
credential. Log in with it and change the password afterwards.

To use a real AI provider instead of the mock agent, add your own API key for
Claude, Gemini, or Groq from the Settings page — keys are stored locally
outside the repo and are never committed.

## Notes

Prototype developed during my internship at Softtech's Clearing & Chargeback
team, published here with their approval. It demonstrates a multi-front-end
.NET architecture (desktop, web, background service) sharing one core
business logic library, plus an AI-agent-in-the-loop decision flow for
ambiguous cases. Reason codes, sample data, and thresholds are illustrative
placeholders, not Softtech's or any institution's actual dispute rules.

## License

Shared for portfolio/viewing purposes only — no reuse license is granted.
See [LICENSE](LICENSE).
