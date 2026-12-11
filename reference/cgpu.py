#!/usr/bin/env python3
"""MACH1 Echo Digital P50i DIG: barra = CPU, superior = RTX 3070,
    inferior = RTX 3060 Ti.

Somente os algarismos do visor sao personalizaveis pelos comandos HID
ja validados. O simbolo W impresso/iluminado junto ao campo inferior
pode continuar aceso, embora o numero represente temperatura (°C).

Protocolo: VID 1A2C, PID 4D84, interface 1, Col07, Feature Report
ID 07, 64 bytes. A barra utiliza os valores capturados 0x30, 0x40,
0x50 para 30..39, 40..49 e 50..59 °C; temperaturas fora disso sao
limitadas aos niveis conhecidos para evitar enviar valores nao testados.

Nao altera firmware, RGB, drivers nem controle do ventilador.
Feche MACH1 DIG e execute o PowerShell como administrador para enviar.
"""

from __future__ import annotations

import argparse
import ctypes
import json
import math
import os
import re
import sys
import time
from dataclasses import dataclass
from typing import Any
from urllib.parse import urlsplit
from urllib.request import urlopen

VID = 0x1A2C
PID = 0x4D84
REPORT_BYTES = 64
REPORT_ID = 0x07
DEFAULT_LHM_URL = "http://127.0.0.1:8085/data.json"


class MonitorError(Exception):
    """Erro previsto de dispositivo ou sensor."""


@dataclass(frozen=True)
class Temperatures:
    cpu: float
    gpu_top: float
    gpu_bottom: float


def encode_number(value: float, source: str) -> bytes:
    """Codifica 0..999 em tres digitos decimais, sem ASCII."""
    if not math.isfinite(value) or not (0 <= value < 999.5):
        raise MonitorError(f"{source}: temperatura invalida para o visor: {value!r}")
    rounded = math.floor(value + 0.5)
    return bytes((rounded // 100, (rounded // 10) % 10, rounded % 10))


def cpu_bar_byte(cpu_c: float) -> int:
    """Somente bytes observados em capturas reais do cooler.

    30..39 °C -> 0x30 (4 blocos observados)
    40..49 °C -> 0x40 (5 blocos confirmados)
    50..59 °C -> 0x50 (nivel previsto, byte capturado)
    Fora do intervalo, mantem minimo/maximo validado.
    """
    if not math.isfinite(cpu_c):
        raise MonitorError("Temperatura da CPU invalida")
    decade = math.floor((cpu_c + 0.5) / 10)
    return min(9, max(3, decade)) << 4


def build_report(temps: Temperatures) -> bytes:
    """Report ID + temp GPU superior + barra CPU + temp GPU inferior."""
    packet = bytearray(REPORT_BYTES)
    packet[0] = REPORT_ID
    packet[1:4] = encode_number(temps.gpu_top, "GPU superior")
    packet[4] = cpu_bar_byte(temps.cpu)
    packet[5:8] = encode_number(temps.gpu_bottom, "GPU inferior")
    return bytes(packet)


def tree_items(tree: Any, parents: tuple[str, ...] = ()):
    if isinstance(tree, list):
        for child in tree:
            yield from tree_items(child, parents)
    elif isinstance(tree, dict):
        label = str(tree.get("Text") or tree.get("Name") or "").strip()
        path = parents + ((label,) if label else ())
        value = tree.get("Value")
        if value is not None:
            yield path, str(value), str(tree.get("Type") or "")
        for child in tree.get("Children", []):
            yield from tree_items(child, path)


def parse_temperature(value: str) -> float | None:
    match = re.search(r"[-+]?\d+(?:[.,]\d+)?", value)
    return float(match.group().replace(",", ".")) if match else None


def cpu_temperatures(tree: Any) -> list[tuple[str, float]]:
    found: list[tuple[str, float]] = []
    for path, text_value, sensor_type in tree_items(tree):
        full_path = " / ".join(path)
        ancestor = " / ".join(path[:-1]).lower()
        lower = full_path.lower()
        last_name = path[-1].lower() if path else ""
        if any(x in lower for x in ("nvidia", "radeon", "geforce", "graphics card", " gpu ")):
            continue
        # Evita temperaturas de motherboard, discos e outros sensores.
        if not re.search(r"\b(cpu|processor)\b|intel\s+core|amd\s+ryzen|threadripper", lower):
            continue
        kind = sensor_type.lower()
        is_temperature = (
            "°c" in text_value.lower()
            or "temperature" in kind
            or "temperature" in ancestor
            or "temperatura" in ancestor
        )
        if not is_temperature:
            continue
        value = parse_temperature(text_value)
        if value is None or not math.isfinite(value) or not (0 <= value <= 130):
            continue
        found.append((full_path, value))
    return found


def select_cpu_temperature(tree: Any, name_contains: str = "") -> tuple[str, float]:
    readings = cpu_temperatures(tree)
    if name_contains:
        readings = [row for row in readings if name_contains.casefold() in row[0].casefold()]
    if not readings:
        raise MonitorError(
            "Sensor de temperatura da CPU nao encontrado. Abra o LibreHardwareMonitor, "
            "ative o servidor web e use --list-cpu para conferir os sensores."
        )

    def rank(row: tuple[str, float]) -> tuple[int, str]:
        leaf = row[0].rsplit(" / ", 1)[-1].lower()
        if "cpu package" in leaf or leaf == "package":
            return (0, row[0])
        if "tctl/tdie" in leaf or "cpu tdie" in leaf:
            return (1, row[0])
        if "cpu core" in leaf or leaf.startswith("core #"):
            return (2, row[0])
        if "cpu" in leaf:
            return (3, row[0])
        return (10, row[0])

    return min(readings, key=rank)


def read_lhm(url: str) -> Any:
    parsed = urlsplit(url)
    if parsed.scheme != "http" or parsed.hostname not in ("127.0.0.1", "localhost"):
        raise MonitorError("A URL deve apontar para HTTP local (localhost ou 127.0.0.1).")
    try:
        with urlopen(url, timeout=2.0) as response:
            return json.load(response)
    except Exception as exc:
        raise MonitorError(
            f"Nao foi possivel ler o LibreHardwareMonitor em {url}. "
            "Abra o programa e habilite Options > Remote Web Server. "
            f"Detalhe: {exc}"
        ) from exc


class NvidiaGpus:
    def __enter__(self):
        try:
            import pynvml
        except ImportError as exc:
            raise MonitorError("Instale nvidia-ml-py: py -3.14 -m pip install nvidia-ml-py") from exc
        self.nvml = pynvml
        try:
            pynvml.nvmlInit()
            self.devices = []
            for i in range(pynvml.nvmlDeviceGetCount()):
                handle = pynvml.nvmlDeviceGetHandleByIndex(i)
                name = pynvml.nvmlDeviceGetName(handle)
                if isinstance(name, bytes):
                    name = name.decode("utf-8", "replace")
                self.devices.append((i, str(name), handle))
            return self
        except Exception as exc:
            try:
                pynvml.nvmlShutdown()
            except Exception:
                pass
            raise MonitorError(f"Falha ao iniciar NVIDIA NVML: {exc}") from exc

    def __exit__(self, *_):
        self.nvml.nvmlShutdown()

    def find(self, query: str):
        matches = [dev for dev in self.devices if query.casefold() in dev[1].casefold()]
        if len(matches) != 1:
            names = "; ".join(f"GPU{idx}: {name}" for idx, name, _ in self.devices)
            raise MonitorError(
                f"Esperava uma GPU para {query!r}, encontrei {len(matches)}. GPUs: {names}"
            )
        return matches[0]

    def temp(self, device) -> float:
        try:
            return float(self.nvml.nvmlDeviceGetTemperature(device[2], self.nvml.NVML_TEMPERATURE_GPU))
        except self.nvml.NVMLError as exc:
            raise MonitorError(f"Falha ao ler temperatura de {device[1]}: {exc}") from exc


class HidDisplay:
    def __enter__(self):
        try:
            import hid
        except ImportError as exc:
            raise MonitorError("Instale hidapi: py -3.14 -m pip install hidapi") from exc
        matches = [
            x for x in hid.enumerate(VID, PID)
            if x.get("usage_page") == 0xFF01
            and x.get("usage") == 1
            and x.get("interface_number") == 1
            and b"col07" in x.get("path", b"").lower()
        ]
        if len(matches) != 1:
            raise MonitorError(
                f"HID: colecao FF01/Col07 nao identificada de maneira unica (encontradas {len(matches)})."
            )
        self.device = hid.device()
        try:
            self.device.open_path(matches[0]["path"])
        except Exception as exc:
            self.device.close()
            raise MonitorError(f"HID: nao foi possivel abrir o painel: {exc}") from exc
        return self

    def send(self, report: bytes):
        try:
            written = self.device.send_feature_report(report)
        except Exception as exc:
            raise MonitorError(f"HID: erro ao enviar relatorio: {exc}") from exc
        if written != len(report):
            try:
                detail = self.device.error()
            except Exception:
                detail = "nao disponivel"
            raise MonitorError(
                f"HID: envio falhou ({written}/{len(report)}). Detalhe: {detail}. "
                "Interrompa os testes; nao repita automaticamente."
            )

    def __exit__(self, *_):
        self.device.close()


def is_admin() -> bool:
    if os.name != "nt":
        return False
    try:
        return bool(ctypes.windll.shell32.IsUserAnAdmin())
    except Exception:
        return False


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="MACH1: barra=temperatura CPU, numeros superiores=RTX 3070, inferiores=RTX 3060 Ti"
    )
    parser.add_argument("--interval", type=float, default=1.0,
                        help="Segundos entre atualizacoes (minimo 1; padrao 1)")
    parser.add_argument("--url", default=DEFAULT_LHM_URL,
                        help="URL local do LibreHardwareMonitor /data.json")
    parser.add_argument("--cpu-temp-match", default="",
                        help="Trecho do nome/caminho do sensor de CPU a utilizar")
    parser.add_argument("--gpu-top-name", default="RTX 3070",
                        help="Identificacao parcial da GPU do campo superior")
    parser.add_argument("--gpu-bottom-name", default="RTX 3060 Ti",
                        help="Identificacao parcial da GPU do campo inferior")
    parser.add_argument("--list-cpu", action="store_true", help="Lista temperaturas de CPU encontradas")
    parser.add_argument("--list-gpus", action="store_true", help="Lista GPUs detectadas pela NVML")
    parser.add_argument("--dry-run", action="store_true", help="Mostra os pacotes sem tocar no USB")
    parser.add_argument("--once", action="store_true", help="Uma atualizacao apenas (bom para primeiro teste)")
    args = parser.parse_args(argv)

    if args.interval < 1.0 or not math.isfinite(args.interval):
        parser.error("--interval deve ser um numero finito >= 1.0")
    if not (args.list_cpu or args.list_gpus or args.dry_run) and not is_admin():
        raise MonitorError("Abra o PowerShell como administrador antes de enviar comandos HID.")

    if args.list_cpu:
        for path, value in cpu_temperatures(read_lhm(args.url)):
            print(f"{value:5.1f} °C  {path}")
        return 0

    if os.name != "nt" and not (args.dry_run or args.list_gpus):
        raise MonitorError("O envio HID foi preparado apenas para Windows.")

    with NvidiaGpus() as nvml:
        for i, name, _ in nvml.devices:
            print(f"GPU{i}: {name}")
        if args.list_gpus:
            return 0

        gpu_top = nvml.find(args.gpu_top_name)
        gpu_bottom = nvml.find(args.gpu_bottom_name)
        if gpu_top[0] == gpu_bottom[0]:
            raise MonitorError("Os campos superior e inferior precisam identificar GPUs diferentes.")

        # Valida sensores ANTES de abrir a interface HID.
        cpu_path, first_cpu_c = select_cpu_temperature(read_lhm(args.url), args.cpu_temp_match)
        print(f"CPU (barra): {cpu_path}")
        print(f"Superior: {gpu_top[1]}; inferior: {gpu_bottom[1]}")
        print("ATENCAO: o indicador 'W' do campo inferior nao vira '°C'. O numero sera temperatura.")
        print("Barra: 30-39°C=0x30, 40-49°C=0x40, 50°C ou mais=0x50; abaixo de 30°C=0x30.")

        def current_reading(cpu_override: float | None = None) -> Temperatures:
            cpu_c = cpu_override
            if cpu_c is None:
                _, cpu_c = select_cpu_temperature(read_lhm(args.url), args.cpu_temp_match)
            return Temperatures(cpu_c, nvml.temp(gpu_top), nvml.temp(gpu_bottom))

        def status_line(vals: Temperatures, packet: bytes) -> str:
            return (
                f"[{time.strftime('%H:%M:%S')}] CPU/barra: {vals.cpu:5.1f} °C "
                f"| RTX 3070/superior: {vals.gpu_top:5.1f} °C "
                f"| RTX 3060 Ti/inferior: {vals.gpu_bottom:5.1f} °C "
                f"| HID: {packet[:8].hex(' ').upper()}"
            )

        initial = current_reading(first_cpu_c)
        build_report(initial)
        if args.dry_run:
            print("MODO SIMULACAO: nenhum comando USB sera enviado.")
            while True:
                vals = initial
                packet = build_report(vals)
                print(status_line(vals, packet), flush=True)
                if args.once:
                    break
                time.sleep(args.interval)
                initial = current_reading()
        else:
            print("Feche MACH1 DIG, inclusive na bandeja, antes deste teste.")
            print("Pressione Ctrl+C para encerrar; ao ocorrer erro HID, a rotina para imediatamente.")
            with HidDisplay() as display:
                while True:
                    vals = initial
                    packet = build_report(vals)
                    display.send(packet)
                    print(status_line(vals, packet), flush=True)
                    if args.once:
                        break
                    time.sleep(args.interval)
                    initial = current_reading()
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        print("\nEncerrado. Interface HID liberada.")
        sys.exit(0)
    except MonitorError as exc:
        print(f"ERRO: {exc}", file=sys.stderr)
        sys.exit(2)
    except (OSError, ValueError) as exc:
        print(f"ERRO de sistema: {exc}", file=sys.stderr)
        sys.exit(3)
