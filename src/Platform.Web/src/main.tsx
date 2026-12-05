import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import "./index.css";
import { App } from "./shell/App.tsx";
import { browserHub } from "./ui/realtime.ts";

const root = document.getElementById("root");
if (root === null) throw new Error("index.html has no #root element.");

createRoot(root).render(
  <StrictMode>
    <App hub={browserHub()} />
  </StrictMode>,
);
