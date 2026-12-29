/* Pure browser-compatible PE32 resource patcher & HTML2EXE packager */
(function (global) {
  'use strict';

  const MAGIC_BYTES = new Uint8Array([0x48, 0x32, 0x45, 0x58, 0x45, 0x31, 0x30, 0x30]); // "H2EXE100"

  const CRC_TABLE = (() => {
    const t = new Uint32Array(256);
    for (let i = 0; i < 256; i++) {
      let c = i;
      for (let j = 0; j < 8; j++) {
        c = (c & 1) ? (0xEDB88320 ^ (c >>> 1)) : (c >>> 1);
      }
      t[i] = c >>> 0;
    }
    return t;
  })();

  function crc32Update(crc, bytes) {
    let c = crc >>> 0;
    for (let i = 0; i < bytes.length; i++) {
      c = (CRC_TABLE[(c ^ bytes[i]) & 0xFF] ^ (c >>> 8)) >>> 0;
    }
    return c >>> 0;
  }

  function computeCrc32Multiple(arrays) {
    let c = 0xFFFFFFFF;
    for (let i = 0; i < arrays.length; i++) {
      c = crc32Update(c, arrays[i]);
    }
    return (c ^ 0xFFFFFFFF) >>> 0;
  }

  function alignUp(val, align) {
    return Math.ceil(val / align) * align;
  }

  function utf16leNull(str) {
    const s = String(str ?? '') + '\0';
    const out = new Uint8Array(s.length * 2);
    const dv = new DataView(out.buffer);
    for (let i = 0; i < s.length; i++) {
      dv.setUint16(i * 2, s.charCodeAt(i), true);
    }
    return out;
  }

  function concatBytes(chunks) {
    let total = 0;
    for (let i = 0; i < chunks.length; i++) total += chunks[i].length;
    const out = new Uint8Array(total);
    let pos = 0;
    for (let i = 0; i < chunks.length; i++) {
      out.set(chunks[i], pos);
      pos += chunks[i].length;
    }
    return out;
  }

  function padTo4(bytes) {
    const rem = bytes.length & 3;
    if (rem === 0) return bytes;
    const out = new Uint8Array(bytes.length + (4 - rem));
    out.set(bytes, 0);
    return out;
  }

  function parseVersionTuple(verStr) {
    const nums = String(verStr || '1.0.0.0')
      .split('.')
      .map(n => {
        const p = parseInt(n, 10);
        return Number.isFinite(p) && p >= 0 ? Math.min(65535, p) : 0;
      });
    while (nums.length < 4) nums.push(0);
    return nums.slice(0, 4);
  }

  function makeVersionBlock(key, valueBytes, wType, children) {
    const keyBytes = utf16leNull(key);
    const headerLen = 6;
    const afterKey = padTo4(new Uint8Array(headerLen + keyBytes.length));
    const parts = [afterKey];

    let wValueLength = 0;
    if (wType === 1) {
      // Text string value: length in WCHARs (including null)
      wValueLength = valueBytes.length / 2;
      parts.push(padTo4(valueBytes));
    } else if (valueBytes && valueBytes.length > 0) {
      wValueLength = valueBytes.length;
      parts.push(padTo4(valueBytes));
    }

    if (children && children.length > 0) {
      for (let i = 0; i < children.length; i++) {
        parts.push(i < children.length - 1 ? padTo4(children[i]) : children[i]);
      }
    }

    const combined = concatBytes(parts);
    const dv = new DataView(combined.buffer);
    dv.setUint16(0, combined.length, true); // wLength
    dv.setUint16(2, wValueLength, true);    // wValueLength
    dv.setUint16(4, wType, true);           // wType
    combined.set(keyBytes, 6);
    return combined;
  }

  function buildVsVersionInfo(meta) {
    const fileVer = parseVersionTuple(meta.fileVersion || meta.version || '1.0.0.0');
    const prodVer = parseVersionTuple(meta.productVersion || meta.version || '1.0.0.0');
    const verString = fileVer.join('.');
    const prodVerString = prodVer.join('.');
    const fileName = meta.originalFilename || 'app.exe';
    const internalName = meta.internalName || fileName;

    const fixed = new Uint8Array(52);
    const fdv = new DataView(fixed.buffer);
    fdv.setUint32(0, 0xFEEF04BD, true); // dwSignature
    fdv.setUint32(4, 0x00010000, true); // dwStrucVersion
    fdv.setUint32(8, ((fileVer[0] & 0xFFFF) << 16) | (fileVer[1] & 0xFFFF), true);
    fdv.setUint32(12, ((fileVer[2] & 0xFFFF) << 16) | (fileVer[3] & 0xFFFF), true);
    fdv.setUint32(16, ((prodVer[0] & 0xFFFF) << 16) | (prodVer[1] & 0xFFFF), true);
    fdv.setUint32(20, ((prodVer[2] & 0xFFFF) << 16) | (prodVer[3] & 0xFFFF), true);
    fdv.setUint32(24, 0x3F, true);      // dwFileFlagsMask
    fdv.setUint32(28, 0, true);         // dwFileFlags
    fdv.setUint32(32, 0x00000004, true);// dwFileOS = VOS__WINDOWS32
    fdv.setUint32(36, 0x00000001, true);// dwFileType = VFT_APP
    fdv.setUint32(40, 0, true);         // dwFileSubtype
    fdv.setUint32(44, 0, true);
    fdv.setUint32(48, 0, true);

    const strings = [
      ['Comments', meta.comments || meta.description || 'Application HTML autonome'],
      ['CompanyName', meta.companyName || 'HTML2EXE Studio'],
      ['FileDescription', meta.fileDescription || meta.title || 'Application HTML'],
      ['FileVersion', verString],
      ['InternalName', internalName],
      ['LegalCopyright', meta.copyright || ''],
      ['OriginalFilename', fileName],
      ['ProductName', meta.productName || meta.title || 'Application HTML'],
      ['ProductVersion', prodVerString]
    ].map(([k, v]) => makeVersionBlock(k, utf16leNull(v), 1, []));

    const stringTable = makeVersionBlock('000004b0', new Uint8Array(0), 1, strings);
    const stringFileInfo = makeVersionBlock('StringFileInfo', new Uint8Array(0), 1, [stringTable]);

    const trans = new Uint8Array(4);
    const tdv = new DataView(trans.buffer);
    tdv.setUint16(0, 0x0000, true); // neutral lang
    tdv.setUint16(2, 0x04B0, true); // Unicode codepage
    const translation = makeVersionBlock('Translation', trans, 0, []);
    const varFileInfo = makeVersionBlock('VarFileInfo', new Uint8Array(0), 1, [translation]);

    return makeVersionBlock('VS_VERSION_INFO', fixed, 0, [varFileInfo, stringFileInfo]);
  }

  /**
   * Parse a .ico file into an array of { width, height, colorCount, planes, bitCount, data: Uint8Array }
   */
  function parseIco(icoBytes) {
    const dv = new DataView(icoBytes.buffer, icoBytes.byteOffset, icoBytes.byteLength);
    if (icoBytes.length < 6) throw new Error('Fichier ICO invalide (trop court).');
    const reserved = dv.getUint16(0, true);
    const type = dv.getUint16(2, true);
    const count = dv.getUint16(4, true);
    if (reserved !== 0 || type !== 1 || count === 0) {
      throw new Error('Format ICO non valide.');
    }
    const entries = [];
    for (let i = 0; i < count; i++) {
      const o = 6 + i * 16;
      if (o + 16 > icoBytes.length) break;
      const width = dv.getUint8(o);
      const height = dv.getUint8(o + 1);
      const colorCount = dv.getUint8(o + 2);
      const planes = dv.getUint16(o + 4, true) || 1;
      const bitCount = dv.getUint16(o + 6, true) || 32;
      const bytesInRes = dv.getUint32(o + 8, true);
      const imageOffset = dv.getUint32(o + 12, true);
      if (imageOffset + bytesInRes > icoBytes.length) continue;
      entries.push({
        width,
        height,
        colorCount,
        planes,
        bitCount,
        data: icoBytes.slice(imageOffset, imageOffset + bytesInRes)
      });
    }
    if (entries.length === 0) throw new Error('Aucune image trouvée dans le fichier ICO.');
    return entries;
  }

  /**
   * Build a valid RT_GROUP_ICON resource from parsed ICO entries (IDs 1..N)
   */
  function buildGroupIcon(entries, startId) {
    const out = new Uint8Array(6 + entries.length * 14);
    const dv = new DataView(out.buffer);
    dv.setUint16(0, 0, true);
    dv.setUint16(2, 1, true);
    dv.setUint16(4, entries.length, true);
    for (let i = 0; i < entries.length; i++) {
      const e = entries[i];
      const o = 6 + i * 14;
      dv.setUint8(o, e.width);
      dv.setUint8(o + 1, e.height);
      dv.setUint8(o + 2, e.colorCount);
      dv.setUint8(o + 3, 0);
      dv.setUint16(o + 4, e.planes || 1, true);
      dv.setUint16(o + 6, e.bitCount || 32, true);
      dv.setUint32(o + 8, e.data.length, true);
      dv.setUint16(o + 12, startId + i, true);
    }
    return out;
  }

  /**
   * Parse the PE32 header and extract section info + existing resources
   */
  function parsePeInfo(stubBytes) {
    const dv = new DataView(stubBytes.buffer, stubBytes.byteOffset, stubBytes.byteLength);
    if (dv.getUint16(0, true) !== 0x5A4D) throw new Error('Stub PE invalide (MZ manquant).');
    const peOff = dv.getUint32(0x3C, true);
    if (dv.getUint32(peOff, true) !== 0x00004550) throw new Error('Stub PE invalide (PE\\0\\0 manquant).');

    const numSec = dv.getUint16(peOff + 6, true);
    const optSize = dv.getUint16(peOff + 20, true);
    const optOff = peOff + 24;
    const magic = dv.getUint16(optOff, true);
    const is64 = magic === 0x20B;
    const secAlign = dv.getUint32(optOff + 32, true);
    const fileAlign = dv.getUint32(optOff + 36, true);
    const ddOff = optOff + (is64 ? 112 : 96);
    const secTableOff = optOff + optSize;

    const sections = [];
    for (let i = 0; i < numSec; i++) {
      const o = secTableOff + i * 40;
      let name = '';
      for (let j = 0; j < 8; j++) {
        const ch = stubBytes[o + j];
        if (ch === 0) break;
        name += String.fromCharCode(ch);
      }
      sections.push({
        index: i,
        headerOff: o,
        name,
        vsize: dv.getUint32(o + 8, true),
        vaddr: dv.getUint32(o + 12, true),
        rawSize: dv.getUint32(o + 16, true),
        rawPtr: dv.getUint32(o + 20, true)
      });
    }

    const rsrcSec = sections.find(s => s.name === '.rsrc');
    const relocSec = sections.find(s => s.name === '.reloc');
    if (!rsrcSec || !relocSec) {
      throw new Error('Sections .rsrc / .reloc introuvables dans le stub.');
    }

    // Extract existing resources from .rsrc
    const existing = [];
    function readDir(relOff, path) {
      const base = rsrcSec.rawPtr + relOff;
      const named = dv.getUint16(base + 12, true);
      const ided = dv.getUint16(base + 14, true);
      for (let i = 0; i < named + ided; i++) {
        const eo = base + 16 + i * 8;
        const id = dv.getUint32(eo, true);
        const ptr = dv.getUint32(eo + 4, true);
        if (ptr & 0x80000000) {
          readDir(ptr & 0x7FFFFFFF, path.concat(id));
        } else {
          const deOff = rsrcSec.rawPtr + ptr;
          const rva = dv.getUint32(deOff, true);
          const size = dv.getUint32(deOff + 4, true);
          const cp = dv.getUint32(deOff + 8, true);
          const fileOff = rsrcSec.rawPtr + (rva - rsrcSec.vaddr);
          existing.push({
            type: path[0],
            name: path[1],
            lang: id,
            codePage: cp,
            data: stubBytes.slice(fileOff, fileOff + size)
          });
        }
      }
    }
    readDir(0, []);

    return { peOff, optOff, ddOff, secAlign, fileAlign, sections, rsrcSec, relocSec, existing };
  }

  /**
   * Build a 3-level PE .rsrc section buffer from flat list of { type, name, lang, codePage, data }
   */
  function buildRsrcSection(resources, rsrcVa) {
    // Group by type -> name -> lang (sorted ascending by integer ID)
    const typesMap = new Map();
    for (const r of resources) {
      if (!typesMap.has(r.type)) typesMap.set(r.type, new Map());
      const namesMap = typesMap.get(r.type);
      if (!namesMap.has(r.name)) namesMap.set(r.name, []);
      namesMap.get(r.name).push(r);
    }

    const sortedTypes = Array.from(typesMap.keys()).sort((a, b) => a - b);

    // First pass: calculate total directory + data entry sizes
    let dirSize = 16 + sortedTypes.length * 8; // Level 1 root dir
    let numDataEntries = 0;

    for (const t of sortedTypes) {
      const namesMap = typesMap.get(t);
      const sortedNames = Array.from(namesMap.keys()).sort((a, b) => a - b);
      dirSize += 16 + sortedNames.length * 8; // Level 2 dir
      for (const n of sortedNames) {
        const langs = namesMap.get(n).slice().sort((a, b) => a.lang - b.lang);
        dirSize += 16 + langs.length * 8; // Level 3 dir
        numDataEntries += langs.length;
      }
    }

    const dataEntriesBase = dirSize;
    const rawDataBase = alignUp(dataEntriesBase + numDataEntries * 16, 8);

    // Second pass: lay out data payloads (8-byte aligned)
    let curDataOff = rawDataBase;
    const placedData = [];
    for (const t of sortedTypes) {
      const namesMap = typesMap.get(t);
      const sortedNames = Array.from(namesMap.keys()).sort((a, b) => a - b);
      for (const n of sortedNames) {
        const langs = namesMap.get(n).slice().sort((a, b) => a.lang - b.lang);
        for (const r of langs) {
          curDataOff = alignUp(curDataOff, 8);
          placedData.push({ r, off: curDataOff });
          curDataOff += r.data.length;
        }
      }
    }

    const totalLen = curDataOff;
    const out = new Uint8Array(totalLen);
    const dv = new DataView(out.buffer);

    let dataIdx = 0;
    let writeL2Off = 16 + sortedTypes.length * 8;
    // Compute total L2 size to know where L3 begins
    let allL2Size = 0;
    for (const t of sortedTypes) {
      allL2Size += 16 + typesMap.get(t).size * 8;
    }
    let writeL3Off = writeL2Off + allL2Size;

    // Write L1 root directory
    dv.setUint16(14, sortedTypes.length, true); // NumberOfIdEntries
    for (let ti = 0; ti < sortedTypes.length; ti++) {
      const t = sortedTypes[ti];
      const namesMap = typesMap.get(t);
      const sortedNames = Array.from(namesMap.keys()).sort((a, b) => a - b);

      const l1Entry = 16 + ti * 8;
      dv.setUint32(l1Entry, t, true);
      dv.setUint32(l1Entry + 4, (0x80000000 | writeL2Off) >>> 0, true);

      // Write L2 directory
      dv.setUint16(writeL2Off + 14, sortedNames.length, true);
      for (let ni = 0; ni < sortedNames.length; ni++) {
        const n = sortedNames[ni];
        const langs = namesMap.get(n).slice().sort((a, b) => a.lang - b.lang);

        const l2Entry = writeL2Off + 16 + ni * 8;
        dv.setUint32(l2Entry, n, true);
        dv.setUint32(l2Entry + 4, (0x80000000 | writeL3Off) >>> 0, true);

        // Write L3 directory
        dv.setUint16(writeL3Off + 14, langs.length, true);
        for (let li = 0; li < langs.length; li++) {
          const item = placedData[dataIdx];
          const deOff = dataEntriesBase + dataIdx * 16;
          dataIdx++;

          const l3Entry = writeL3Off + 16 + li * 8;
          dv.setUint32(l3Entry, item.r.lang, true);
          dv.setUint32(l3Entry + 4, deOff, true);

          // Write IMAGE_RESOURCE_DATA_ENTRY
          dv.setUint32(deOff, rsrcVa + item.off, true);
          dv.setUint32(deOff + 4, item.r.data.length, true);
          dv.setUint32(deOff + 8, item.r.codePage || 0, true);
          dv.setUint32(deOff + 12, 0, true);

          // Copy payload bytes
          out.set(item.r.data, item.off);
        }
        writeL3Off += 16 + langs.length * 8;
      }
      writeL2Off += 16 + sortedNames.length * 8;
    }

    return out;
  }

  /**
   * Standard Windows PE CheckSum (RFC-style 16-bit fold + file length)
   */
  function computePeChecksum(peBytes, checksumFieldOff) {
    const len = peBytes.length;
    let sum = 0;
    const dv = new DataView(peBytes.buffer, peBytes.byteOffset, peBytes.byteLength);
    for (let i = 0; i < len; i += 2) {
      if (i === checksumFieldOff || i === checksumFieldOff + 2) continue;
      const word = (i + 1 < len) ? dv.getUint16(i, true) : peBytes[i];
      sum += word;
      if (sum > 0xFFFFFFFF) {
        sum = (sum & 0xFFFFFFFF) + Math.floor(sum / 0x100000000);
      }
      // Keep folded to avoid JS precision issues
      sum = (sum & 0xFFFF) + (sum >>> 16);
    }
    sum = (sum & 0xFFFF) + (sum >>> 16);
    sum = (sum & 0xFFFF) + (sum >>> 16);
    return ((sum + len) >>> 0);
  }

  /**
   * Patch stub.exe with custom icon (.ico bytes) and/or VersionInfo metadata
   */
  function patchStubPe(stubBytes, options) {
    const info = parsePeInfo(stubBytes);
    const { optOff, ddOff, secAlign, fileAlign, rsrcSec, relocSec, existing } = info;

    let resources = existing.slice();

    // Replace icon resources if custom ICO provided
    if (options && options.icoBytes && options.icoBytes.length > 0) {
      const icoEntries = parseIco(options.icoBytes);
      resources = resources.filter(r => r.type !== 3 && r.type !== 14);
      for (let i = 0; i < icoEntries.length; i++) {
        resources.push({
          type: 3, // RT_ICON
          name: i + 1,
          lang: 0,
          codePage: 0,
          data: icoEntries[i].data
        });
      }
      resources.push({
        type: 14, // RT_GROUP_ICON
        name: 32512,
        lang: 0,
        codePage: 0,
        data: buildGroupIcon(icoEntries, 1)
      });
    }

    // Replace VS_VERSION_INFO if metadata provided
    if (options && options.versionMeta) {
      resources = resources.filter(r => r.type !== 16);
      resources.push({
        type: 16, // RT_VERSION
        name: 1,
        lang: 0,
        codePage: 0,
        data: buildVsVersionInfo(options.versionMeta)
      });
    }

    const newRsrcData = buildRsrcSection(resources, rsrcSec.vaddr);
    const newRsrcRawSize = alignUp(newRsrcData.length, fileAlign);
    const newRsrcPadded = new Uint8Array(newRsrcRawSize);
    newRsrcPadded.set(newRsrcData, 0);

    const relocData = stubBytes.slice(relocSec.rawPtr, relocSec.rawPtr + relocSec.vsize);
    const relocRawSize = alignUp(relocData.length, fileAlign);
    const relocPadded = new Uint8Array(relocRawSize);
    relocPadded.set(relocData, 0);

    const prefix = stubBytes.slice(0, rsrcSec.rawPtr);
    const out = concatBytes([prefix, newRsrcPadded, relocPadded]);
    const dv = new DataView(out.buffer);

    const newRelocVa = rsrcSec.vaddr + alignUp(newRsrcData.length, secAlign);
    const newRelocRawPtr = rsrcSec.rawPtr + newRsrcRawSize;
    const newSizeOfImage = alignUp(newRelocVa + relocData.length, secAlign);

    // Update .rsrc section header
    dv.setUint32(rsrcSec.headerOff + 8, newRsrcData.length, true);
    dv.setUint32(rsrcSec.headerOff + 16, newRsrcRawSize, true);

    // Update .reloc section header
    dv.setUint32(relocSec.headerOff + 12, newRelocVa, true);
    dv.setUint32(relocSec.headerOff + 20, newRelocRawPtr, true);

    // Update Optional Header fields
    dv.setUint32(optOff + 8, newRsrcRawSize + relocRawSize, true); // SizeOfInitializedData
    dv.setUint32(optOff + 56, newSizeOfImage, true);               // SizeOfImage

    // Update Data Directories: [2] Resource, [5] Base Relocation
    dv.setUint32(ddOff + 2 * 8, rsrcSec.vaddr, true);
    dv.setUint32(ddOff + 2 * 8 + 4, newRsrcData.length, true);
    dv.setUint32(ddOff + 5 * 8, newRelocVa, true);
    dv.setUint32(ddOff + 5 * 8 + 4, relocData.length, true);

    // Update PE CheckSum
    const csOff = optOff + 64;
    dv.setUint32(csOff, 0, true);
    const cs = computePeChecksum(out, csOff);
    dv.setUint32(csOff, cs, true);

    return out;
  }

  /**
   * Append payload + manifest JSON + CRC32 trailer to a patched PE stub
   * files: Array<{ path: string, bytes: Uint8Array, mime: string, gzip: boolean }>
   */
  function buildHtml2Exe(stubBytes, files, config, peOptions) {
    const patchedStub = patchStubPe(stubBytes, peOptions || {});

    const payloadParts = [];
    const fileEntries = [];
    let offset = 0;

    for (let i = 0; i < files.length; i++) {
      const f = files[i];
      payloadParts.push(f.bytes);
      fileEntries.push({
        path: f.path,
        offset,
        length: f.bytes.length,
        mime: f.mime,
        gzip: Boolean(f.gzip)
      });
      offset += f.bytes.length;
    }

    const payloadBytes = concatBytes(payloadParts);
    const manifestObj = {
      v: 1,
      title: config.title || 'Application HTML',
      appId: config.appId || 'html2exe-app',
      entry: config.entry || 'index.html',
      width: Number(config.width) || 1200,
      height: Number(config.height) || 800,
      mode: config.mode || 'window',
      frame: config.frame || 'frameless',
      engine: config.engine || 'auto',
      bgColor: config.bgColor || '#121216',
      hoverControls: config.hoverControls !== false,
      allowResize: config.allowResize !== false,
      persistData: Boolean(config.persistData),
      allowDevTools: config.allowDevTools !== false,
      singleInstance: Boolean(config.singleInstance),
      injectFavicon: config.injectFavicon !== false,
      iconFile: config.iconFile || '',
      files: fileEntries
    };

    const encoder = new TextEncoder();
    const manifestBytes = encoder.encode(JSON.stringify(manifestObj));
    const crc = computeCrc32Multiple([payloadBytes, manifestBytes]);

    const trailer = new Uint8Array(20);
    const tdv = new DataView(trailer.buffer);
    tdv.setUint32(0, manifestBytes.length, true);
    tdv.setUint32(4, payloadBytes.length, true);
    tdv.setUint32(8, crc, true);
    trailer.set(MAGIC_BYTES, 12);

    return concatBytes([patchedStub, payloadBytes, manifestBytes, trailer]);
  }

  const api = {
    parseIco,
    patchStubPe,
    buildHtml2Exe,
    computeCrc32Multiple
  };

  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  } else {
    global.Html2ExeBuilder = api;
  }
})(typeof window !== 'undefined' ? window : globalThis);
