"""Прокси для разработки: Parley на ПК без VPN ходит к OpenRouter через Mac.

Пускает только CONNECT на openrouter.ai:443, остальное отклоняет — это не открытый прокси.
Запуск на Mac:  python3 build/dev-proxy.py [порт]   (по умолчанию 8899)
В Parley на ПК: «Прокси для перевода» = http://<IP Mac>:8899
"""
import asyncio
import sys

ALLOWED = {("openrouter.ai", 443)}


async def pipe(reader, writer):
    try:
        while data := await reader.read(65536):
            writer.write(data)
            await writer.drain()
    except (ConnectionError, asyncio.CancelledError):
        pass
    finally:
        writer.close()


async def handle(client_reader, client_writer):
    peer = client_writer.get_extra_info("peername")
    try:
        head = await client_reader.readuntil(b"\r\n\r\n")
        method, target, _ = head.split(b"\r\n", 1)[0].decode().split(" ", 2)
        host, _, port = target.rpartition(":")
        if method != "CONNECT" or (host, int(port or 0)) not in ALLOWED:
            client_writer.write(b"HTTP/1.1 403 Forbidden\r\n\r\n")
            print(f"{peer[0]} denied {method} {target}", flush=True)
            return
        upstream_reader, upstream_writer = await asyncio.open_connection(host, int(port))
        client_writer.write(b"HTTP/1.1 200 Connection established\r\n\r\n")
        await client_writer.drain()
        print(f"{peer[0]} -> {target}", flush=True)
        await asyncio.gather(pipe(client_reader, upstream_writer), pipe(upstream_reader, client_writer))
    except (ValueError, ConnectionError, asyncio.IncompleteReadError) as error:
        print(f"{peer[0]} error {error}", flush=True)
    finally:
        client_writer.close()


async def main():
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8899
    server = await asyncio.start_server(handle, "0.0.0.0", port)
    print(f"dev proxy on :{port}, only openrouter.ai:443", flush=True)
    async with server:
        await server.serve_forever()


asyncio.run(main())
