// A TCP proxy that delays every chunk the same time each way, to stand in for a reader's slow circuit: on localhost a
// server render lands between two keys, so a field the server writes back to never loses a letter (Fhi.Metadata-l9l2n.237).
//
// Usage: node delay-proxy.mjs <listen port> <target port> <ms each way>
import net from 'node:net';

const [listen, target, ms] = process.argv.slice(2).map(Number);
if (![listen, target, ms].every(n => Number.isInteger(n) && n > 0)) {
  console.error('usage: node delay-proxy.mjs <listen port> <target port> <ms each way>');
  process.exit(2);
}

net.createServer(client => {
  const server = net.connect(target, 'localhost');
  const pipe = (from, to) => {
    from.on('data', chunk => setTimeout(() => { if (!to.destroyed) to.write(chunk); }, ms));
    // After the chunks already on their way, so the end of a response is not cut off.
    from.on('end', () => setTimeout(() => to.end(), ms));
    from.on('error', () => to.destroy());
    from.on('close', () => setTimeout(() => to.destroy(), ms * 2));
  };
  pipe(client, server);
  pipe(server, client);
}).listen(listen, '127.0.0.1');
