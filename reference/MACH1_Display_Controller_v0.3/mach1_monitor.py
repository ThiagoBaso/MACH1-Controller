"""MACH1 Echo Digital P50i DIG — monitor em tempo real (Windows).

Leituras:
  CPU: LibreHardwareMonitor, servidor HTTP local /data.json.
  GPU: NVIDIA NVML (pacote nvidia-ml-py).

Escrita:
  HID 1A2C:4D84, interface 1, colecao FF01/Col07, Feature Report 0x07
  de 64 bytes. Numeros validados pelo usuario; quinto byte associado a
  faixas de temperatura 30-39, 40-49 e 50-59 (captura de estresse).

Nao modifica firmware, drivers, protecao ou velocidade do ventilador.
Execute com o programa MACH1 DIG fechado (inclusive na bandeja).
"""

from __future__ import annotations

import argparse
import json
import math
import re
import sys
import time
from dataclasses import dataclass
from typing import Any
from urllib import error, request

VID = 0x1A2C
PID = 0x4D84
REPORT_ID = 0x07
REPORT_BYTES = 64


class MonitorError(Exception):
    pass


@dataclass(frozen=True)
class Reading:
    label: str
    temperature_c: float
    watts: float


def encode_digits(value: float, metric: str) -> bytes:
    if not math.isfinite(value) or not (0 <= value <= 999.49):
        raise MonitorError(f"{metric}: valor fora do intervalo do visor (0..999): {value!r}")
    number = int(math.floor(value + 0.5))
    return bytes((number // 100, (number // 10) % 10, number % 10))


def build_report(reading: Reading, bar_mode: str = "observed") -> bytes:
    """Monta Feature Report de 64 bytes.

    O byte 4 (indice zero) segue a dezena da temperatura nas capturas:
      30..39 -> 0x30; 40..49 -> 0x40; 50..59 -> 0x50.
    Isso pode controlar a barra, mas sua funcao visual exata nao foi provada.
    Fora de 30..59, limita aos valores ja observados (0x30 ou 0x50),
    sem extrapolar para bytes que nao foram capturados.
    O modo legacy preserva 0x30, como as versoes anteriores.
    """
    if bar_mode not in ("observed", "legacy"):
        raise MonitorError(f"Modo de barra invalido: {bar_mode}")
    temp_digits = encode_digits(reading.temperature_c, "Temperatura")
    watts_digits = encode_digits(reading.watts, "Potencia")
    temp_rounded = temp_digits[0] * 100 + temp_digits[1] * 10 + temp_digits[2]
    decade = min(5, max(3, temp_rounded // 10))
    bar_byte = (decade << 4) if bar_mode == "observed" else 0x30
    data = bytearray([REPORT_ID, 0, 0, 0, bar_byte, 0, 0, 0] + [0] * 56)
    data[1:4] = temp_digits
    data[5:8] = watts_digits
    assert len(data) == REPORT_BYTES
    return bytes(data)


class Display:
    """Acesso HID com diagnostico e abertura opcional por envio.

    O modo --reopen-each-send replica o ciclo do script customizado
    que foi validado no hardware: abrir -> enviar -> fechar.
    """
    def __init__(self, reopen_each_send: bool = False, bar_mode: str = "observed"):
        self.bar_mode = bar_mode
        self._device = None
        self._hid = None
        self._path = None
        self.reopen_each_send = reopen_each_send

    def _new_device(self):
        dev = self._hid.device()
        try:
            dev.open_path(self._path)
            return dev
        except Exception as exc:
            try:
                dev.close()
            except Exception:
                pass
            raise MonitorError(f"HID: falha ao abrir FF01/Col07: {exc}. "
                               "Feche o MACH1 DIG e outros controladores HID.") from exc

    def __enter__(self):
        try:
            import hid
        except ImportError as exc:
            raise MonitorError("Falta hidapi. Instale: py -3.14 -m pip install hidapi") from exc
        matches = [
            item for item in hid.enumerate(VID, PID)
            if item.get("usage_page") == 0xFF01
            and item.get("usage") == 1
            and item.get("interface_number") == 1
            and b"col07" in item.get("path", b"").lower()
        ]
        if len(matches) != 1:
            raise MonitorError(f"HID: esperada 1 colecao FF01/Col07, encontradas {len(matches)}")
        self._hid = hid
        self._path = matches[0]["path"]
        if not self.reopen_each_send:
            self._device = self._new_device()
        return self

    @staticmethod
    def _error_text(device) -> str:
        try:
            detail = device.error()
            if isinstance(detail, bytes):
                detail = detail.decode("utf-8", errors="replace")
            return str(detail or "nao fornecido pelo driver")
        except Exception:
            return "nao disponivel"

    def send(self, reading: Reading):
        packet = build_report(reading, bar_mode=self.bar_mode)
        ephemeral = self.reopen_each_send
        dev = self._new_device() if ephemeral else self._device
        try:
            try:
                count = dev.send_feature_report(packet)
            except Exception as exc:
                raise MonitorError(
                    f"HID: send_feature_report gerou {type(exc).__name__}: {exc}. "
                    f"Pacote: {packet[:8].hex(' ').upper()}"
                ) from exc
            if count != len(packet):
                raise MonitorError(
                    f"HID: envio falhou ({count}/{len(packet)} bytes). "
                    f"Detalhe: {self._error_text(dev)}. "
                    f"Pacote: {packet[:8].hex(' ').upper()}"
                )
        finally:
            if ephemeral:
                dev.close()

    def __exit__(self, exc_type, exc_value, exc_tb):
        if self._device is not None:
            self._device.close()
            self._device = None


def walk_nodes(node: Any, parents: tuple[str, ...] = ()):
    if isinstance(node, list):
        for entry in node:
            yield from walk_nodes(entry, parents)
    elif isinstance(node, dict):
        label = str(node.get("Text") or node.get("Name") or "").strip()
        path = parents + ((label,) if label else ())
        if node.get("Value") is not None:
            yield path, str(node.get("Value")), str(node.get("Type") or "")
        for child in node.get("Children", []):
            yield from walk_nodes(child, path)


def parse_numeric(raw: str) -> float | None:
    match = re.search(r"[-+]?\d+(?:[.,]\d+)?", raw)
    return float(match.group(0).replace(",", ".")) if match else None


def read_cpu_json(url: str, timeout: float = 2.0) -> Any:
    if not (url.startswith("http://127.0.0.1:") or url.startswith("http://localhost:")):
        raise MonitorError("Por seguranca, use apenas URL do LibreHardwareMonitor local (localhost/127.0.0.1).")
    try:
        with request.urlopen(url, timeout=timeout) as response:
            return json.load(response)
    except (error.HTTPError, error.URLError, TimeoutError, ValueError) as exc:
        raise MonitorError(
            "Nao consegui acessar LibreHardwareMonitor. Abra o app e ative "
            "Options > Remote Web Server (porta padrao 8085). "
            f"Endereco consultado: {url}"
        ) from exc


def cpu_sensor_candidates(tree: Any) -> list[tuple[str, str, float, str]]:
    sensors = []
    for path, raw_value, sensor_type in walk_nodes(tree):
        path_text = " / ".join(path)
        ancestor = " / ".join(path[:-1]).lower()
        # Evita coletar sensores de GPU, discos etc.
        if "gpu" in ancestor or "nvidia" in ancestor or "radeon" in ancestor:
            continue
        is_cpu = bool(re.search(r"\b(cpu|processor|intel\s+(?:core|pentium|celeron)|amd\s+(?:ryzen|threadripper))\b", path_text.lower()))
        if not is_cpu:
            continue
        value = parse_numeric(raw_value)
        if value is None or not math.isfinite(value):
            continue
        unit_type = sensor_type.lower()
        if "°c" in raw_value.lower() or "temperature" in unit_type or "temperature" in ancestor or "temperatura" in ancestor:
            kind = "temp"
        elif re.search(r"\bw\b", raw_value.lower()) or "power" in unit_type or "power" in ancestor or "potencia" in ancestor:
            kind = "power"
        else:
            continue
        sensors.append((kind, path_text, value, raw_value))
    return sensors


def select_cpu_reading(tree: Any, temp_contains: str = "", power_contains: str = "") -> Reading:
    sensors = cpu_sensor_candidates(tree)

    def find(kind: str, override: str):
        relevant = [s for s in sensors if s[0] == kind]
        if override:
            relevant = [s for s in relevant if override.lower() in s[1].lower()]
            if not relevant:
                raise MonitorError(f"Sensor {kind!r} contendo {override!r} nao encontrado. Use --list-cpu.")
        if not relevant:
            raise MonitorError(f"Nenhum sensor de CPU do tipo {kind!r} encontrado. Use --list-cpu.")

        def priority(row):
            path = row[1].lower()
            name = path.rsplit(" / ", 1)[-1]
            if "cpu package" in name or name == "package":
                return 0
            if kind == "temp" and ("tctl/tdie" in name or "cpu tdie" in name):
                return 1
            if kind == "power" and "cpu" in name and "cores" in name:
                return 2
            if kind == "temp" and "cpu" in name and "core" in name:
                return 2
            return 10

        return min(relevant, key=priority)

    temp = find("temp", temp_contains)
    power = find("power", power_contains)
    return Reading("CPU", temp[2], power[2])


class GpuSensors:
    def __init__(self):
        try:
            import pynvml
        except ImportError as exc:
            raise MonitorError("Falta nvidia-ml-py. Instale: py -3.14 -m pip install nvidia-ml-py") from exc
        self.nvml = pynvml
        try:
            self.nvml.nvmlInit()
            self.gpus = [self.nvml.nvmlDeviceGetHandleByIndex(i) for i in range(self.nvml.nvmlDeviceGetCount())]
        except Exception as exc:
            raise MonitorError("NVML indisponivel. Confira o driver NVIDIA instalado.") from exc

    def names(self) -> list[str]:
        names = []
        for i, handle in enumerate(self.gpus):
            name = self.nvml.nvmlDeviceGetName(handle)
            if isinstance(name, bytes):
                name = name.decode("utf-8", "replace")
            names.append(f"GPU{i}: {name}")
        return names

    def read(self, index: int) -> Reading:
        if index < 0 or index >= len(self.gpus):
            raise MonitorError(f"GPU{index} inexistente. GPUs detectadas: {len(self.gpus)}")
        try:
            handle = self.gpus[index]
            temperature = self.nvml.nvmlDeviceGetTemperature(handle, self.nvml.NVML_TEMPERATURE_GPU)
            power = self.nvml.nvmlDeviceGetPowerUsage(handle) / 1000.0
            return Reading(f"GPU{index}", float(temperature), float(power))
        except self.nvml.NVMLError as exc:
            raise MonitorError(f"GPU{index}: nao foi possivel ler temperatura ou potencia ({exc})") from exc

    def close(self):
        self.nvml.nvmlShutdown()


def main() -> int:
    p = argparse.ArgumentParser(description="MACH1 Display Controller — CPU/GPU em tempo real")
    p.add_argument("--mode", choices=["cpu", "gpu0", "gpu1", "cycle"], default="cpu",
                   help="Qual hardware mostrar no painel (padrao: cpu)")
    p.add_argument("--interval", type=float, default=1.0, help="Segundos entre atualizacoes, minimo 0.5")
    p.add_argument("--cycle-seconds", type=float, default=5.0, help="Tempo por hardware em modo cycle")
    p.add_argument("--cycle-sources", default="cpu,gpu0,gpu1", help="Fontes do ciclo, separadas por virgula")
    p.add_argument("--url", default="http://127.0.0.1:8085/data.json", help="URL local do LibreHardwareMonitor")
    p.add_argument("--cpu-temp-match", default="", help="Trecho do caminho do sensor de temperatura CPU")
    p.add_argument("--cpu-power-match", default="", help="Trecho do caminho do sensor de potencia CPU")
    p.add_argument("--list-cpu", action="store_true", help="Listar sensores de CPU do LibreHardwareMonitor")
    p.add_argument("--list-gpus", action="store_true", help="Listar GPUs por indice NVML")
    p.add_argument("--dry-run", action="store_true", help="Mostrar dados e pacotes sem abrir nem atualizar o HID")
    p.add_argument("--once", action="store_true", help="Executar somente uma atualizacao")
    p.add_argument("--bar-mode", choices=["observed", "legacy"], default="observed",
                   help="observed: byte 0x30/0x40/0x50 conforme dezena; legacy: fixo 0x30")
    p.add_argument("--reopen-each-send", action="store_true",
                   help="Abrir e fechar a colecao HID a cada envio (teste alternativo)")
    args = p.parse_args()

    if args.interval < 0.5 or args.cycle_seconds < 1.0:
        p.error("--interval >= 0.5 e --cycle-seconds >= 1.0 sao obrigatorios")
    if sys.platform != "win32" and not (args.dry_run or args.list_cpu):
        p.error("O controle do display e o NVML foram preparados para Windows")

    if args.list_cpu:
        sensors = cpu_sensor_candidates(read_cpu_json(args.url))
        if not sensors:
            print("Nenhum sensor de CPU encontrado. Verifique as opcoes do LibreHardwareMonitor.")
            return 2
        for kind, name, value, raw in sensors:
            print(f"{kind:5} {raw:>12}  {name}")
        return 0

    sources = [args.mode] if args.mode != "cycle" else [s.strip().lower() for s in args.cycle_sources.split(",")]
    if not sources or any(s not in ("cpu", "gpu0", "gpu1") for s in sources):
        p.error("--cycle-sources deve conter apenas cpu,gpu0,gpu1, sem repeticoes invalidas")

    needs_gpu = args.list_gpus or any(s.startswith("gpu") for s in sources)
    gpu = GpuSensors() if needs_gpu else None
    try:
        if args.list_gpus:
            for line in gpu.names():
                print(line)
            return 0

        if gpu:
            print("GPUs NVML: " + " | ".join(gpu.names()))

        def get_reading(source: str) -> Reading:
            if source == "cpu":
                return select_cpu_reading(read_cpu_json(args.url), args.cpu_temp_match, args.cpu_power_match)
            return gpu.read(int(source[-1]))

        # Verifica sensor antes de qualquer escrita no HID.
        initial = get_reading(sources[0])
        build_report(initial, bar_mode=args.bar_mode)
        print(f"Primeira leitura: {initial.label}: {initial.temperature_c:.1f} °C / {initial.watts:.1f} W")
        if args.dry_run:
            print("MODO TESTE: nenhum pacote sera enviado ao USB.")
        else:
            print("IMPORTANTE: feche o MACH1 DIG (inclusive na bandeja) antes de iniciar.")
        print("Pressione Ctrl+C para encerrar.")

        class NullDisplay:
            def __enter__(self): return self
            def __exit__(self, *_): return None
            def send(self, _): return None

        display = NullDisplay() if args.dry_run else Display(reopen_each_send=args.reopen_each_send, bar_mode=args.bar_mode)
        with display:
            start = time.monotonic()
            previous_source = None
            while True:
                elapsed = time.monotonic() - start
                idx = int(elapsed // args.cycle_seconds) % len(sources) if args.mode == "cycle" else 0
                source = sources[idx]
                try:
                    reading = initial if previous_source is None else get_reading(source)
                    report = build_report(reading, bar_mode=args.bar_mode)
                    display.send(reading)
                    timestamp = time.strftime("%H:%M:%S")
                    print(f"[{timestamp}] {reading.label:5} | {reading.temperature_c:5.1f} °C | {reading.watts:6.1f} W | "
                          f"HID: {report[:8].hex(' ').upper()}" + (" (simulado, sem envio)" if args.dry_run else ""), flush=True)
                except MonitorError as exc:
                    # Nao mascarar erro HID com aviso por segundo. Uma falha de
                    # transmissao encerra o teste e preserva seu diagnostico.
                    if str(exc).startswith("HID:"):
                        raise
                    # Nunca substitui sensor ausente por valores inventados.
                    print(f"AVISO: {exc} — nenhuma atualizacao enviada neste ciclo.", file=sys.stderr, flush=True)
                if args.once:
                    break
                previous_source = source
                time.sleep(args.interval)
    finally:
        if gpu is not None:
            gpu.close()
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        print("\nEncerrado pelo usuario. Interface HID liberada.")
        sys.exit(0)
    except MonitorError as exc:
        print(f"ERRO: {exc}", file=sys.stderr)
        sys.exit(2)
    except OSError as exc:
        print(f"ERRO de sistema/HID: {exc}", file=sys.stderr)
        sys.exit(3)
