import crypto from "crypto";
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import zlib from "zlib";

const root = path.dirname(fileURLToPath(import.meta.url));
const extensionDir = path.join(root, "approval-notify");
const pemPath = path.join(root, "approval-notify.pem");
const distDir = path.join(root, "dist");
const packedFiles = [
  "manifest.json",
  "background.js",
  "content.js",
  "icon16.png",
  "icon32.png",
  "icon48.png",
  "icon128.png"
];

function varint(value) {
  const bytes = [];
  let rest = value;
  while (rest > 127) {
    bytes.push((rest & 0x7f) | 0x80);
    rest = Math.floor(rest / 128);
  }
  bytes.push(rest);
  return Buffer.from(bytes);
}

function bytesField(fieldNumber, data) {
  return Buffer.concat([varint((fieldNumber << 3) | 2), varint(data.length), data]);
}

function u32(value) {
  const buffer = Buffer.alloc(4);
  buffer.writeUInt32LE(value >>> 0, 0);
  return buffer;
}

function zipStore(files) {
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const file of files) {
    const name = Buffer.from(file.name, "utf8");
    const crc = zlib.crc32(file.data) >>> 0;
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(0, 8);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(file.data.length, 18);
    local.writeUInt32LE(file.data.length, 22);
    local.writeUInt16LE(name.length, 26);
    const localFull = Buffer.concat([local, name, file.data]);
    locals.push(localFull);

    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(file.data.length, 20);
    central.writeUInt32LE(file.data.length, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt32LE(offset, 42);
    centrals.push(Buffer.concat([central, name]));
    offset += localFull.length;
  }
  const centralDir = Buffer.concat(centrals);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(files.length, 8);
  end.writeUInt16LE(files.length, 10);
  end.writeUInt32LE(centralDir.length, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, centralDir, end]);
}

function loadKeys() {
  if (!fs.existsSync(pemPath)) {
    const { privateKey } = crypto.generateKeyPairSync("rsa", { modulusLength: 2048 });
    fs.writeFileSync(pemPath, privateKey.export({ type: "pkcs1", format: "pem" }));
  }
  const pem = fs.readFileSync(pemPath, "utf8");
  const privateKey = crypto.createPrivateKey(pem);
  const publicKeyDer = crypto.createPublicKey(privateKey).export({ type: "spki", format: "der" });
  return { pem, privateKey, publicKeyDer };
}

function extensionIdFromKey(publicKeyDer) {
  const crxId = crypto.createHash("sha256").update(publicKeyDer).digest().subarray(0, 16);
  let id = "";
  for (const byte of crxId) {
    id += String.fromCharCode(97 + (byte >> 4), 97 + (byte & 0x0f));
  }
  return { crxId, id };
}

function writeManifest(publicKeyDer) {
  const manifestPath = path.join(extensionDir, "manifest.json");
  const manifest = JSON.parse(fs.readFileSync(manifestPath, "utf8"));
  const key = publicKeyDer.toString("base64");
  manifest.key = key;
  const ordered = {
    manifest_version: manifest.manifest_version,
    name: manifest.name,
    version: manifest.version,
    key: manifest.key,
    description: manifest.description
  };
  for (const [name, value] of Object.entries(manifest)) {
    if (!(name in ordered)) ordered[name] = value;
  }
  fs.writeFileSync(manifestPath, JSON.stringify(ordered, null, 2) + "\n");
  return ordered.version;
}

function packCrx(privateKey, publicKeyDer, crxId) {
  const files = packedFiles.map((name) => ({
    name,
    data: fs.readFileSync(path.join(extensionDir, name))
  }));
  const zip = zipStore(files);
  const signedHeaderData = bytesField(1, crxId);
  const dataToSign = Buffer.concat([
    Buffer.from("CRX3 SignedData\0", "utf8"),
    u32(signedHeaderData.length),
    signedHeaderData,
    zip
  ]);
  const signature = crypto.sign("sha256", dataToSign, privateKey);
  const verified = crypto.verify(
    "sha256",
    dataToSign,
    crypto.createPublicKey(privateKey),
    signature
  );
  if (!verified) throw new Error("CRX 서명을 확인하지 못했습니다.");
  if (Buffer.from("CRX3 SignedData\0", "utf8").length !== 16) {
    throw new Error("서명 헤더 길이가 16바이트가 아닙니다.");
  }
  const proof = Buffer.concat([bytesField(1, publicKeyDer), bytesField(2, signature)]);
  const header = Buffer.concat([bytesField(2, proof), bytesField(10000, signedHeaderData)]);
  return Buffer.concat([Buffer.from("Cr24"), u32(3), u32(header.length), header, zip]);
}

const { privateKey, publicKeyDer } = loadKeys();
const { crxId, id } = extensionIdFromKey(publicKeyDer);
const version = writeManifest(publicKeyDer);
fs.mkdirSync(distDir, { recursive: true });
const crx = packCrx(privateKey, publicKeyDer, crxId);
const crxPath = path.join(distDir, "approval-notify.crx");
fs.writeFileSync(crxPath, crx);
fs.writeFileSync(path.join(distDir, "extension-id.txt"), id);
fs.writeFileSync(path.join(distDir, "version.txt"), version);
if (!crx.subarray(0, 4).equals(Buffer.from("Cr24"))) throw new Error("CRX 헤더가 없습니다.");
const headerSize = crx.readUInt32LE(8);
if (!crx.subarray(12 + headerSize, 16 + headerSize).equals(Buffer.from("PK\u0003\u0004"))) {
  throw new Error("CRX 안에 ZIP이 없습니다.");
}
console.log(`${id} ${version}`);
