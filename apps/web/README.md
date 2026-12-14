# ProcessLens Web

React and TypeScript dashboard foundation for ProcessLens, a synthetic equipment-data and statistical process control (SPC) flagship project.

> **Synthetic data only.** Equipment, lots, recipes, measurements, alerts, yields, and timestamps in the demo dataset are invented for software demonstration and testing. They do not represent a real fab, plant, customer, operator, or production process.

## What is included

- Equipment status cards for synthetic etch, lithography, metrology, and deposition tools
- Equipment, lot, recipe and shift filters
- Equipment and lot drill-down summaries
- Simulation scenarios for normal variation, drift, spike, and missing data
- Accessible SVG SPC trend chart with center line and upper/lower control limits
- SPC alerts table with acknowledgement form, operator comments and audit trail
- CSV, JSON and KNIME-compatible measurement exports
- Typed dashboard API client
- Graceful built-in synthetic demo-data fallback when the API is unavailable or returns an unexpected payload
- Responsive, keyboard-accessible interface with no external UI component dependency
- Playwright end-to-end tests for dashboard load, synthetic labelling, filtering, alert visibility, and missing-data behaviour

## Run locally

```bash
npm install
npm run dev
```

Open <http://127.0.0.1:5173>.

The dashboard works without the backend. If `/api/dashboard` cannot be reached, the UI clearly switches to **Demo fallback** and uses the built-in synthetic dataset.

## API contract

By default the web app requests:

```http
GET /api/dashboard?equipmentId=all&lotId=all&scenario=normal&recipe=all&shift=all
```

During development, Vite proxies `/api` to `http://127.0.0.1:5080`. Override the proxy target when starting Vite:

```bash
VITE_API_PROXY_TARGET=http://127.0.0.1:5000 npm run dev
```

Or point the browser client at another API base URL:

```bash
VITE_API_BASE_URL=https://example.invalid/api npm run dev
```

The response must match `DashboardData` in `src/lib/types.ts` and include `"synthetic": true`. Invalid or unavailable responses trigger the demo fallback instead of breaking the dashboard.

## Verification

```bash
npm run typecheck
npm run build
npm run test:e2e
```

Playwright starts a production preview automatically unless `PLAYWRIGHT_BASE_URL` is set. Install its Chromium browser once if needed:

```bash
npx playwright install chromium
```

## Structure

```text
src/
  App.tsx                  Dashboard composition and filter state
  components/SpcChart.tsx  Accessible SVG SPC chart
  lib/api.ts               Typed API client and fallback handling
  lib/demoData.ts          Deterministic synthetic demo dataset
  lib/types.ts             Dashboard domain types
  styles.css               Responsive industrial dashboard styling
e2e/
  dashboard.spec.ts        Playwright user-flow tests
```
