/**
 * Copies AdminLTE / Bootstrap / Bootstrap Icons dist files into wwwroot.
 * Run: npm run copy-assets
 */
const fs = require("fs");
const path = require("path");

function ensureDir(dir) {
  fs.mkdirSync(dir, { recursive: true });
}

function copyFile(src, dest) {
  ensureDir(path.dirname(dest));
  fs.copyFileSync(src, dest);
  console.log(`  ${src} -> ${dest}`);
}

function copyGlobFiles(srcDir, destDir, filter) {
  ensureDir(destDir);
  for (const name of fs.readdirSync(srcDir)) {
    if (filter && !filter(name)) continue;
    const src = path.join(srcDir, name);
    if (fs.statSync(src).isFile()) {
      copyFile(src, path.join(destDir, name));
    }
  }
}

console.log("Copying frontend assets to wwwroot...");

copyGlobFiles(
  "node_modules/admin-lte/dist/css",
  "wwwroot/lib/adminlte/css",
  (n) => n.startsWith("adminlte") && !n.includes("docs") && !n.includes(".rtl")
);

copyGlobFiles(
  "node_modules/admin-lte/dist/js",
  "wwwroot/lib/adminlte/js",
  (n) => n.startsWith("adminlte") && !n.includes(".esm")
);

copyFile(
  "node_modules/bootstrap/dist/css/bootstrap.min.css",
  "wwwroot/lib/bootstrap/dist/css/bootstrap.min.css"
);
copyFile(
  "node_modules/bootstrap/dist/css/bootstrap.min.css.map",
  "wwwroot/lib/bootstrap/dist/css/bootstrap.min.css.map"
);
copyFile(
  "node_modules/bootstrap/dist/js/bootstrap.bundle.min.js",
  "wwwroot/lib/bootstrap/dist/js/bootstrap.bundle.min.js"
);
copyFile(
  "node_modules/bootstrap/dist/js/bootstrap.bundle.min.js.map",
  "wwwroot/lib/bootstrap/dist/js/bootstrap.bundle.min.js.map"
);

copyFile(
  "node_modules/bootstrap-icons/font/bootstrap-icons.min.css",
  "wwwroot/lib/bootstrap-icons/bootstrap-icons.min.css"
);
copyFile(
  "node_modules/bootstrap-icons/font/bootstrap-icons.css",
  "wwwroot/lib/bootstrap-icons/bootstrap-icons.css"
);
copyGlobFiles(
  "node_modules/bootstrap-icons/font/fonts",
  "wwwroot/lib/bootstrap-icons/fonts"
);

copyFile(
  "node_modules/@popperjs/core/dist/umd/popper.min.js",
  "wwwroot/lib/popper/popper.min.js"
);

console.log("Done.");
