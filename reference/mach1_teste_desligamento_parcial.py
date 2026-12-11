"""Experimentos controlados de desligamento parcial do MACH1 P50i DIG.

O programa monta APENAS Feature Reports HID do formato numerico ja identificado:
  ID 07 | temperatura 3 digitos | barra/unidade | potencia 3 digitos | 56 zeros

NAO modifica firmware ou drivers. Envia no maximo UM pacote por execucao.
IMPORTANTE: zeros nos campos podem aparecer como '000', nao necessariamente apagar LEDs.

Exemplos:
  py -3.14 mach1_teste_desligamento_parcial.py --modo sem-potencia
  py -3.14 mach1_teste_desligamento_parcial.py --modo sem-potencia --enviar
"""
from __future__ import annotations

import argparse
import csv
import ctypes
import os
import subprocess
import sys

VID, PID = 0x1A2C, 0x4D84
TAMANHO_RELATORIO = 64
# Valores NAO sao sensores reais. Os campos foram observados separadamente nas capturas.
# As combinacoes para testes parciais sao experimentais e podem nao funcionar.
TESTES = {
    "referencia": (42, 15, 0x40, "042 C + 015 W + barra (referencia conhecida)"),
    "sem-potencia": (42, 0, 0x40, "Teste: zerar somente os algarismos de potencia"),
    "sem-temperatura": (0, 15, 0x40, "Teste: zerar somente os algarismos de temperatura"),
    "somente-barra": (0, 0, 0x40, "Teste: deixar somente nivel da barra nao zerado"),
    "somente-temperatura": (42, 0, 0x00, "Teste experimental: somente temperatura diferente de zero"),
    "somente-potencia": (0, 15, 0x00, "Teste experimental: somente potencia diferente de zero"),
    "sem-barra": (42, 15, 0x00, "Teste experimental: zerar campo da barra/unidade"),
    "apagar-tudo": (0, 0, 0x00, "Pacote de apagamento total observado no software original"),
}


def digitos3(n: int) -> bytes:
    if not (0 <= n <= 999):
        raise ValueError("Valores numericos devem estar entre 0 e 999")
    return bytes((n // 100, (n // 10) % 10, n % 10))


def montar_pacote(modo: str) -> bytes:
    temperatura, watts, barra, _ = TESTES[modo]
    payload = bytearray(64)
    payload[0] = 0x07
    payload[1:4] = digitos3(temperatura)
    payload[4] = barra
    payload[5:8] = digitos3(watts)
    return bytes(payload)


def software_original_aberto() -> bool:
    # Se a consulta falhar, preferimos nao emitir um comando.
    resultado = subprocess.run(
        ["tasklist", "/FI", "IMAGENAME eq DeviceDriver.exe", "/FO", "CSV", "/NH"],
        capture_output=True, text=True, errors="replace", check=False, timeout=8,
    )
    if resultado.returncode:
        raise RuntimeError("Nao foi possivel verificar se DeviceDriver.exe esta aberto")
    for row in csv.reader(resultado.stdout.splitlines()):
        if row and row[0].strip().casefold() == "devicedriver.exe":
            return True
    return False


def administrador() -> bool:
    try:
        return bool(ctypes.windll.shell32.IsUserAnAdmin())
    except Exception:
        return False


def transmitir(payload: bytes) -> int:
    if sys.platform != "win32":
        print("BLOQUEADO: o envio HID foi preparado somente para Windows.")
        return 2
    if not administrador():
        print("BLOQUEADO: abra o PowerShell como administrador (necessario nos testes anteriores).")
        return 3
    try:
        if software_original_aberto():
            print("BLOQUEADO: feche MACH1 DIG / DeviceDriver.exe inclusive na bandeja.")
            return 4
    except (OSError, subprocess.TimeoutExpired, RuntimeError) as e:
        print(f"BLOQUEADO: verificacao do processo falhou: {e}")
        return 4

    try:
        import hid
    except ImportError:
        print("Falta hidapi. Instale: py -3.14 -m pip install hidapi")
        return 5

    alvos = [
        d for d in hid.enumerate(VID, PID)
        if d.get("usage_page") == 0xFF01
        and d.get("usage") == 1
        and d.get("interface_number") == 1
        and b"col07" in d.get("path", b"").lower()
    ]
    if len(alvos) != 1:
        print(f"BLOQUEADO: esperada exatamente 1 interface FF01/Col07; encontradas {len(alvos)}.")
        return 6

    print("Dispositivo:", alvos[0]["path"].decode("utf-8", "replace"))
    print("ATENCAO: combinacoes parciais nao foram validadas pelo fabricante.")
    print("O envio pode travar o display; se ocorrer erro, NAO repita.")
    if input("Digite ENVIAR para uma unica transmissao: ").strip() != "ENVIAR":
        print("Cancelado: nenhum comando enviado.")
        return 0

    device = hid.device()
    try:
        device.open_path(alvos[0]["path"])
        enviados = device.send_feature_report(payload)
        if enviados != TAMANHO_RELATORIO:
            try:
                descricao = device.error()
            except Exception:
                descricao = "nao disponivel"
            print(f"ERRO HID: retorno {enviados}/{TAMANHO_RELATORIO}; detalhe: {descricao}")
            print("Interrompa os testes. Nao repita o comando.")
            return 7
        print("64 bytes aceitos pelo HID. Observe quais elementos realmente acenderam.")
        return 0
    except OSError as e:
        print(f"ERRO HID: {e}")
        print("Interrompa os testes. Nao repita o comando.")
        return 8
    finally:
        device.close()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--modo", choices=sorted(TESTES), required=True)
    parser.add_argument("--enviar", action="store_true", help="Habilita uma unica transmissao HID")
    args = parser.parse_args()
    payload = montar_pacote(args.modo)
    print("MODO:", args.modo)
    print("OBJETIVO:", TESTES[args.modo][3])
    print("8 primeiros bytes:", payload[:8].hex(" ").upper())
    print("56 bytes finais:", "zero")
    print("Tamanho:", len(payload))
    print("IMPORTANTE: campo zerado nao significa necessariamente segmento apagado.")
    if not args.enviar:
        print("SIMULACAO: nenhum comando foi enviado. Use --enviar para tentar o teste.")
        return 0
    return transmitir(payload)


if __name__ == "__main__":
    raise SystemExit(main())
