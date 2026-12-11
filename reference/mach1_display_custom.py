"""Teste controlado para o MACH1 Echo Digital P50i DIG (Windows).

Requisito: py -3.14 -m pip install hidapi
Exemplo:   py -3.14 mach1_display_custom.py --temp 42 --watts 15

Envia UMA vez um HID Feature Report de 64 bytes para a colecao
1A2C:4D84 / FF01, usando o formato inferido da captura original.
Os valores sao simulados: NAO sao leituras reais de sensores.
Nao altera firmware ou drivers.
"""

import argparse
import sys

import hid

VID = 0x1A2C
PID = 0x4D84
REPORT_ID = 0x07
REPORT_LEN = 64


def digits3(number: int) -> bytes:
    """Representa numero decimal como tres algarismos em bytes 0..9."""
    return bytes((number // 100, (number // 10) % 10, number % 10))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--temp", type=int, default=42, help="Temperatura simulada em °C (0..99)")
    parser.add_argument("--watts", type=int, default=15, help="Potencia simulada em W (0..99)")
    args = parser.parse_args()

    if sys.platform != "win32":
        parser.error("Este teste foi preparado para Windows.")
    if not (0 <= args.temp <= 99 and 0 <= args.watts <= 99):
        parser.error("Neste teste, --temp e --watts devem ficar entre 0 e 99.")

    matches = [
        d for d in hid.enumerate(VID, PID)
        if d.get("usage_page") == 0xFF01
        and d.get("usage") == 1
        and d.get("interface_number") == 1
        and b"col07" in d["path"].lower()
    ]
    if len(matches) != 1:
        print(f"Cancelado: esperada exatamente 1 colecao FF01/Col07; encontradas {len(matches)}.")
        return 2

    # Base identica ao pacote validado: 07 00 03 06 30 00 00 04 + 56 zeros.
    payload = bytearray([0x07, 0x00, 0x03, 0x06, 0x30, 0x00, 0x00, 0x04] + [0] * 56)
    payload[1:4] = digits3(args.temp)
    payload[5:8] = digits3(args.watts)
    assert len(payload) == REPORT_LEN

    print("Dispositivo:", matches[0]["path"].decode("utf-8", errors="replace"))
    print(f"Valores SIMULADOS: {args.temp:03d} °C e {args.watts:03d} W")
    print("Primeiros 8 bytes:", payload[:8].hex(" ").upper())
    print("Feche completamente o software MACH1 antes de continuar.")
    print("Aviso: pacotes personalizados podem ter comportamento nao documentado.")
    if input("Digite ENVIAR para transmitir UMA vez: ").strip() != "ENVIAR":
        print("Cancelado; nada enviado.")
        return 0

    device = hid.device()
    try:
        device.open_path(matches[0]["path"])
        sent = device.send_feature_report(bytes(payload))
        if sent != REPORT_LEN:
            print(f"Aviso: enviados {sent} bytes; esperados {REPORT_LEN}.")
            return 3
        print("Relatorio enviado (64 bytes). Confira o display.")
    except OSError as exc:
        print("Falha HID:", exc)
        return 4
    finally:
        device.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
