# HomeBudget

| Setting | Value |
|---|---|
| **Interactivity Mode** | Server |
| **Interactivity Scope** | Per-page |

Pages use static server-side rendering by default. Apply `InteractiveServer` only to components that need interactive events. Keep `Routes` and `HeadOutlet` free of a global render mode.

Put routed components in `Components/Pages` and shared UI in `Components`. Interactive editors call the budget service directly. The service creates a database context for each operation, so a SignalR circuit never owns a long-lived context.
