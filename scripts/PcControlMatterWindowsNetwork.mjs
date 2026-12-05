import { readFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

// matter.js 0.18.1 reports Windows IPv6 zones to the mDNS responder,
// whose interface lookups and outgoing packets require adapter names.
export function resolveMdnsInterface(value, interfaces = os.networkInterfaces()) {
    if (typeof value !== 'string' || !/^\d+$/.test(value)) return value;
    for (const [name, addresses] of Object.entries(interfaces)) {
        if (addresses?.some(address => address.family === 'IPv6' && String(address.scopeid) === value)) {
            return name;
        }
    }
    return value;
}

export function installMdnsInterfaceFix(SocketClass, getInterfaces = os.networkInterfaces) {
    const originalOnData = SocketClass.prototype.onData;
    SocketClass.prototype.onData = function (listener) {
        if (this.port !== 5353) return originalOnData.call(this, listener);
        return originalOnData.call(this, (sourceInterface, ...args) => {
            listener(resolveMdnsInterface(sourceInterface, getInterfaces()), ...args);
        });
    };
}

const bridgeExecutable = process.argv[1];
if (process.platform === 'win32' && path.basename(bridgeExecutable ?? '') === 'matterbridge.js') {
    const require = createRequire(pathToFileURL(bridgeExecutable));
    const packageRoot = path.resolve(path.dirname(require.resolve('@matter/nodejs')), '..', '..');
    const metadata = JSON.parse(await readFile(path.join(packageRoot, 'package.json'), 'utf8'));
    if (metadata.version === '0.18.1') {
        const moduleUrl = pathToFileURL(path.join(packageRoot, 'dist', 'esm', 'net', 'NodeJsUdpSocket.js'));
        const { NodeJsUdpSocket } = await import(moduleUrl.href);
        installMdnsInterfaceFix(NodeJsUdpSocket);
        console.info('[PcControl] Windows mDNS interface fix enabled for matter.js 0.18.1.');
    }
    else {
        console.info(`[PcControl] Windows mDNS interface fix skipped for matter.js ${metadata.version}; verify discovery after upgrades.`);
    }
}
