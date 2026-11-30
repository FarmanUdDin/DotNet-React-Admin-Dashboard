# AdminFlow frontend

React 19 + TypeScript + Vite + Tailwind CSS v4 single-page app for AdminFlow.

```bash
npm install
npm run dev          # http://localhost:5173 — requires the API on https://localhost:7083
npm test             # unit and integration tests (Vitest + MSW)
npm run lint && npm run type-check && npm run build
```

The browser calls `/api/v1` on its own origin and Vite proxies it to the API, because the
`SameSite=Strict` refresh cookie only works same-site. Architecture, authentication flow and
conventions: [../docs/frontend-architecture.md](../docs/frontend-architecture.md).
