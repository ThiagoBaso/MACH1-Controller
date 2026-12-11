"""MACH1 Echo Digital P50i DIG — investigacao controlada de HID (Windows).

Requisitos:
  py -3.14 -m pip install hidapi

Comandos:
  py -3.14 mach1_hid_probe.py              # somente leitura
  py -3.14 mach1_hid_probe.py --replay     # envia UM pacote conhecido, se houver alvo unico

Nao altera firmware, drivers ou configuracoes USB. --replay envia um relatorio
HID Feature capturado anteriormente, somente se uma colecao candidata tiver
FeatureReportByteLength exatamente 64. Feche o aplicativo MACH1 antes do teste.
"""

from __future__ import annotations
import argparse
import ctypes
from ctypes import wintypes
import os
import sys
import hid

VID = 0x1A2C
PID = 0x4D84
REPORT_SIZE = 64
CAPTURED_REPORT = bytes([0x07, 0x00, 0x03, 0x06, 0x30, 0x00, 0x00, 0x04] + [0] * (REPORT_SIZE - 8))


class HIDP_CAPS(ctypes.Structure):
    _fields_ = [
        ("Usage", wintypes.USHORT),
        ("UsagePage", wintypes.USHORT),
        ("InputReportByteLength", wintypes.USHORT),
        ("OutputReportByteLength", wintypes.USHORT),
        ("FeatureReportByteLength", wintypes.USHORT),
        ("Reserved", wintypes.USHORT * 17),
        ("NumberLinkCollectionNodes", wintypes.USHORT),
        ("NumberInputButtonCaps", wintypes.USHORT),
        ("NumberInputValueCaps", wintypes.USHORT),
        ("NumberInputDataIndices", wintypes.USHORT),
        ("NumberOutputButtonCaps", wintypes.USHORT),
        ("NumberOutputValueCaps", wintypes.USHORT),
        ("NumberOutputDataIndices", wintypes.USHORT),
        ("NumberFeatureButtonCaps", wintypes.USHORT),
        ("NumberFeatureValueCaps", wintypes.USHORT),
        ("NumberFeatureDataIndices", wintypes.USHORT),
    ]


def query_caps(path: bytes) -> HIDP_CAPS | None:
    """Consulta descritor HID sem enviar dados ao hardware."""
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    hid_dll = ctypes.WinDLL("hid", use_last_error=True)
    create_file = kernel32.CreateFileW
    create_file.argtypes = (
        wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID,
        wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE,
    )
    create_file.restype = wintypes.HANDLE
    close_handle = kernel32.CloseHandle
    close_handle.argtypes = (wintypes.HANDLE,)
    close_handle.restype = wintypes.BOOL
    get_preparsed = hid_dll.HidD_GetPreparsedData
    get_preparsed.argtypes = (wintypes.HANDLE, ctypes.POINTER(ctypes.c_void_p))
    get_preparsed.restype = wintypes.BOOL
    free_preparsed = hid_dll.HidD_FreePreparsedData
    free_preparsed.argtypes = (ctypes.c_void_p,)
    free_preparsed.restype = wintypes.BOOL
    get_caps = hid_dll.HidP_GetCaps
    get_caps.argtypes = (ctypes.c_void_p, ctypes.POINTER(HIDP_CAPS))
    get_caps.restype = ctypes.c_long

    handle = create_file(path.decode("utf-8"), 0, 3, None, 3, 0, None)
    if handle is None or handle == ctypes.c_void_p(-1).value:
        print("    Nao foi possivel abrir para consulta:", ctypes.WinError(ctypes.get_last_error()))
        return None
    try:
        prepared = ctypes.c_void_p()
        if not get_preparsed(handle, ctypes.byref(prepared)):
            print("    Nao foi possivel obter dados HID:", ctypes.WinError(ctypes.get_last_error()))
            return None
        try:
            caps = HIDP_CAPS()
            status = get_caps(prepared, ctypes.byref(caps)) & 0xFFFFFFFF
            if status != 0x00110000:
                print("    HidP_GetCaps retornou:", hex(status))
                return None
            return caps
        finally:
            free_preparsed(prepared)
    finally:
        close_handle(handle)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--replay", action="store_true", help="Envia uma vez o pacote original, com protecoes")
    args = parser.parse_args()
    if os.name != "nt":
        print("Este teste deve ser executado no Windows.")
        return 1

    devices = [d for d in hid.enumerate(VID, PID) if d["usage_page"] >= 0xFF00]
    print(f"Colecoes proprietarias de {VID:04X}:{PID:04X}: {len(devices)}")
    compatible = []
    for i, d in enumerate(devices, 1):
        path = d["path"]
        print(f"\n[{i}] usage_page=0x{d['usage_page']:04X}, usage=0x{d['usage']:04X}")
        print("    path:", path.decode("utf-8", errors="replace"))
        caps = query_caps(path)
        if caps is None:
            continue
        print("    tamanhos HID: entrada={}, saida={}, feature={}".format(
            caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength
        ))
        if caps.FeatureReportByteLength == REPORT_SIZE:
            compatible.append(d)

    if not args.replay:
        print("\nSomente leitura: nenhum comando foi enviado ao display.")
        print("Envie os valores de 'tamanhos HID' para verificar a colecao correta.")
        return 0

    if len(compatible) != 1:
        print(f"\nReplay cancelado: havia {len(compatible)} colecoes compativeis. Precisa haver exatamente 1.")
        return 2

    print("\nATENCAO: fechou o software MACH1 e confirmou que o display apagou?")
    answer = input("Digite ENVIAR para transmitir um pacote HID gravado na captura: ").strip()
    if answer != "ENVIAR":
        print("Cancelado. Nenhum pacote enviado.")
        return 0

    dev = hid.device()
    try:
        dev.open_path(compatible[0]["path"])
        count = dev.send_feature_report(CAPTURED_REPORT)
        print(f"Relatorio original transmitido: {count} bytes (solicitados: {len(CAPTURED_REPORT)}).")
        print("Observe se o display acendeu com valores iguais aos da captura.")
    except OSError as exc:
        print("Falha ao enviar pacote:", exc)
        return 3
    finally:
        dev.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
