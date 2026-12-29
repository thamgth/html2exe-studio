const fs = require('fs');
const path = require('path');

const root = 'C:/Users/ameve/.gemini/antigravity/scratch/html-to-exe';
const stubPath = path.join(root, 'stub/stub.exe');
const peBuilderPath = path.join(root, 'pe-builder.js');
const templatePath = path.join(root, 'site_template.html');
const outPath = path.join(root, 'index.html');

const stubB64 = fs.readFileSync(stubPath).toString('base64');
const peBuilderCode = fs.readFileSync(peBuilderPath, 'utf8');
let html = fs.readFileSync(templatePath, 'utf8');

html = html.replace('/*__STUB_BASE64__*/', () => `window.__HTML2EXE_STUB_B64__ = "${stubB64}";`);
html = html.replace('/*__PE_BUILDER__*/', () => peBuilderCode);

fs.writeFileSync(outPath, html, 'utf8');
console.log(`Built self-contained ${outPath} (${fs.statSync(outPath).size} bytes, stub=${stubB64.length} b64 chars)`);
