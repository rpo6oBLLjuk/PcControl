import assert from 'node:assert/strict';
import test from 'node:test';
import { installMdnsInterfaceFix, resolveMdnsInterface } from '../PcControlMatterWindowsNetwork.mjs';

const interfaces = {
    Ethernet: [{ family: 'IPv4', address: '192.168.1.6' }, { family: 'IPv6', scopeid: 18 }],
    VPN: [{ family: 'IPv6', scopeid: 38 }],
};

test('resolves Windows zones while preserving adapter names and unknown values', () => {
    assert.equal(resolveMdnsInterface('18', interfaces), 'Ethernet');
    assert.equal(resolveMdnsInterface('38', interfaces), 'VPN');
    assert.equal(resolveMdnsInterface('99', interfaces), '99');
    assert.equal(resolveMdnsInterface('Ethernet', interfaces), 'Ethernet');
    assert.equal(resolveMdnsInterface(undefined, interfaces), undefined);
});

test('normalizes only mDNS callbacks and preserves packet data and subscription cleanup', () => {
    class Socket {
        constructor(port) { this.port = port; }
        onData(listener) {
            this.listener = listener;
            return { close: () => { this.closed = true; } };
        }
    }
    installMdnsInterfaceFix(Socket, () => interfaces);
    const packet = Buffer.from([0, 1, 2]);
    for (const [port, expected] of [[5353, 'Ethernet'], [5540, '18']]) {
        const socket = new Socket(port);
        let received;
        const subscription = socket.onData((...args) => { received = args; });
        socket.listener('18', '192.168.1.18', 5353, packet);
        assert.deepEqual(received.slice(0, 3), [expected, '192.168.1.18', 5353]);
        assert.equal(received[3], packet);
        subscription.close();
        assert.equal(socket.closed, true);
    }
});
