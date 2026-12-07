"""Disposable loopback MQTT/TLS fixture. Only the public CA leaves this process."""
import base64
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
import socket
import ssl
import tempfile

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import ExtendedKeyUsageOID, NameOID

SERIAL = 'DEMOH2D01'

def certificate(label, key, issuer, signing_key, is_ca):
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, label)])
    now = datetime.now(timezone.utc)
    builder = (x509.CertificateBuilder().subject_name(name).issuer_name(issuer or name)
               .public_key(key.public_key()).serial_number(x509.random_serial_number())
               .not_valid_before(now - timedelta(minutes=5)).not_valid_after(now + timedelta(hours=2))
               .add_extension(x509.BasicConstraints(ca=is_ca, path_length=None), critical=True))
    if not is_ca:
        builder = builder.add_extension(x509.ExtendedKeyUsage([ExtendedKeyUsageOID.SERVER_AUTH]), critical=False)
    return builder.sign(signing_key, hashes.SHA256())

def receive(sock, count):
    buf = bytearray()
    while len(buf) < count:
        piece = sock.recv(count-len(buf))
        if not piece:
            raise EOFError()
        buf.extend(piece)
    return bytes(buf)

def packet(sock):
    header = receive(sock, 1)[0]
    size = 0
    for shift in range(0, 28, 7):
        digit = receive(sock, 1)[0]
        size += (digit & 127) << shift
        if not digit & 128:
            return header, receive(sock, size)
    raise ValueError('invalid frame')

def publish(sock, fields):
    name = ('device/'+SERIAL+'/report').encode()
    payload = len(name).to_bytes(2,'big') + name + json.dumps({'print':fields}).encode()
    size = len(payload)
    header = bytearray([0x30])
    while size >= 128:
        header.append((size % 128) | 128)
        size //= 128
    header.append(size)
    sock.sendall(header + payload)

def interact(sock, job):
    kind, body = packet(sock)
    assert kind == 0x10 and body.startswith(b'\x00\x04MQTT\x04\xc2') and b'\x00\x04bblp' in body
    sock.sendall(b'\x20\x02\x00\x00')
    kind, body = packet(sock)
    assert kind == 0x82 and body[4:-1] == ('device/'+SERIAL+'/report').encode()
    sock.sendall(b'\x90\x03\x00\x01\x00')
    kind, body = packet(sock)
    length = int.from_bytes(body[:2], 'big')
    assert kind == 0x30 and body[2:length+2] == ('device/'+SERIAL+'/request').encode()
    assert json.loads(body[length+2:]) == {'pushing':{'sequence_id':'0','command':'pushall'}}
    if job == 0:
        publish(sock, {'gcode_state':'RUNNING','layer_num':128,'total_layer_num':320,'mc_percent':43})
        publish(sock, {'layer_num':129})
        publish(sock, {'gcode_state':'PAUSE','stg_cur':6})
    else:
        publish(sock, {'gcode_state':'RUNNING','layer_num':151,'total_layer_num':320})

with tempfile.TemporaryDirectory() as folder, socket.socket() as listener:
    rootkey = rsa.generate_private_key(65537, 2048)
    root = certificate('Layer Light test CA', rootkey, None, rootkey, True)
    key = rsa.generate_private_key(65537, 2048)
    leaf = certificate(SERIAL, key, root.subject, rootkey, False)
    certpath, keypath = Path(folder)/'cert.pem', Path(folder)/'key.pem'
    certpath.write_bytes(leaf.public_bytes(serialization.Encoding.PEM))
    keypath.write_bytes(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    ctx.load_cert_chain(certpath, keypath)
    listener.bind(('127.0.0.1', 0))
    listener.listen()
    listener.settimeout(25)
    print(listener.getsockname()[1], flush=True)
    print(base64.b64encode(root.public_bytes(serialization.Encoding.DER)).decode(), flush=True)
    def expect_rejection():
        raw, _ = listener.accept()
        try:
            with ctx.wrap_socket(raw, server_side=True) as tls:
                assert not tls.recv(1)
        except (ssl.SSLError, ConnectionError):
            pass
    expect_rejection()  # Previously paired to a different printer
    expect_rejection()  # Unknown authority, even for a first-time connection
    raw, _ = listener.accept()
    with ctx.wrap_socket(raw, server_side=True) as tls:
        assert packet(tls)[0] == 0x10
        tls.sendall(b'\x20\x02\x00\x05')  # A wrong access code must not commit the pairing.
    for attempt in range(2):
        raw, _ = listener.accept()
        with ctx.wrap_socket(raw, server_side=True) as tls:
            tls.settimeout(8)
            interact(tls, attempt)
