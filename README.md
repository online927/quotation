# TS Quotation

Quotation software for T.SAIFUDDIN & CO. that works with TallyPrime.

- Reads customers and items from Tally. Tally is never changed.
- Makes quotations and proforma invoices as PDF.
- Apps for Windows, Mac and Android.
- One central server keeps the quotation numbering for every PC.

## Documents

- [Setup](docs/SETUP.md): installing the server and the apps, connecting Tally and Gmail.
- [Architecture](docs/ARCHITECTURE.md): how the parts fit together.
- [Changes](docs/PHASES.md): what changed in each round.

## Build

Requires the .NET 10 SDK.

```bash
dotnet test                                   # run all tests
dotnet run --project tools/Tally.Simulator    # simulated Tally for testing
dotnet run --project src/Quotation.Server     # the server
dotnet run --project src/Quotation.Desktop    # the desktop app
```
