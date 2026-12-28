import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
const root = new URL("./dist/index.html", import.meta.url);
const port = Number(process.env.PORT || 4173);
createServer(async (req,res) => {
  const path = new URL(req.url || "/", "http://127.0.0.1").pathname;
  if (path === "/download" || path === "/checksum") {
    res.writeHead(302,{location:"https://github.com/dunglang05-jpg/lam1cham2/releases/download/v0.2.0-preview/"+(path==="/download"?"LamMotCham.exe":"LamMotCham.exe.sha256")});res.end();return;
  }
  if (path !== "/" && path !== "/index.html") {
    res.writeHead(404,{"content-type":"text/plain; charset=utf-8"}); res.end("Not found"); return;
  }
  try {
    const body = await readFile(fileURLToPath(root));
    res.writeHead(200,{"content-type":"text/html; charset=utf-8","cache-control":"no-store"});
    res.end(body);
  } catch {
    res.writeHead(503,{"content-type":"text/plain; charset=utf-8"}); res.end("Run npm run build first");
  }
}).listen(port,"127.0.0.1",()=>console.log("Demo: http://127.0.0.1:"+port));
