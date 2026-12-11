"""Diagnostico de uma unica escrita HID no MACH1 Echo Digital P50i DIG.

NAO altera firmware nem drivers. Usa somente o pacote e a colecao HID
ja validados no PC do usuario. Para diagnostico, feche MACH1 DIG antes.

  py -3.14 mach1_hid_diagnostic.py --temp 42 --watts 15
  py -3.14 mach1_hid_diagnostic.py --temp 42 --watts 19
"""
from __future__ import annotations

import argparse
import os
import subprocess
import sys

VID, PID, REPORT_LEN = 0x1A2C, 0x4D84, 64


def packet(temp: int, watts: int) -> bytes:
    if not 0 <= temp <= 99 or not 0 <= watts <= 99:
        raise ValueError("Para este diagnostico, informe valores entre 0 e 99.")
    result = bytearray(bytes.fromhex("07 00 03 06 30 00 00 04") + bytes(56))
    result[1:4] = bytes([temp // 100, (temp // 10) % 10, temp % 10])
    result[5:8] = bytes([watts // 100, (watts // 10) % 10, watts % 10])
    return bytes(result)


def mach1_running() -> bool:
    # Usa o nome do processo observado pelo usuario; sem encerrar nada.
    try:
        p = subprocess.run(["tasklist", "/FI", "IMAGENAME eq DeviceDriver.exe", "/FO", "CSV", "/NH"],
                           capture_output=True, text=True, check=False, timeout=5)
        return any('"DeviceDriver.exe"' in line for line in p.stdout.splitlines())
    except (OSError, subprocess.TimeoutExpired):
        print("Aviso: nao foi possivel verificar se DeviceDriver.exe esta ativo.")
        return False


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--temp", type=int, default=42)
    ap.add_argument("--watts", type=int, default=15)
    args = ap.parse_args()

    if os.name != "nt":
        ap.error("Este diagnostico deve ser executado no Windows.")
    try:
        data = packet(args.temp, args.watts)
    except ValueError as e:
        ap.error(str(e))
    try:
        import hid
    except ImportError:
        print("Falta hidapi: py -3.14 -m pip install hidapi")
        return 2

    print(f"Pacote: {data[:8].hex(' ').upper()} + 56 zeros; comprimento: {len(data)}")
    print(f"Numeros de teste (nao sao sensores): {args.temp:03d} C / {args.watts:03d} W")
    if mach1_running():
        print("BLOQUEADO: DeviceDriver.exe parece estar em execucao.")
        print("Feche MACH1 DIG, inclusive na bandeja, e repita.")
        return 3

    matches = [item for item in hid.enumerate(VID, PID)
               if item.get("usage_page") == 0xFF01
               and item.get("usage") == 1
               and item.get("interface_number") == 1
               and b"col07" in item.get("path", b"").lower()]
    if len(matches) != 1:
        print(f"BLOQUEADO: esperada uma interface FF01/Col07, obtidas {len(matches)}.")
        return 4
    print("Interface:", matches[0]["path"].decode("utf-8", "replace"))
    print("Este teste envia apenas UM relatorio ao controlador identificado.")
    if input("Digite ENVIAR para prosseguir: ").strip() != "ENVIAR":
        print("Cancelado.")
        return 0

    device = hid.device()
    try:
        device.open_path(matches[0]["path"])
        try:
            n = device.send_feature_report(data)
        except OSError as e:
            print("ERRO HID:", repr(e))
            return 5
        if n == REPORT_LEN:
            print("SUCESSO: 64 bytes aceitos. Verifique o display.")
            return 0
        try:
            error = device.error()
        except Exception as e:
            error = f"Nao disponivel ({e})"
        print(f"FALHA: retorno {n}/64; detalhes: {error}")
        return 6
    except OSError as e:
        print("ERRO ao abrir dispositivo:", repr(e))
        return 7
    finally:
        device.close()


if __name__ == "__main__":
    raise SystemExit(main())
