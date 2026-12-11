import unittest
from unittest.mock import patch
from types import SimpleNamespace

from mach1_monitor import (Reading, MonitorError, Display, build_report,
                           cpu_sensor_candidates, select_cpu_reading)

SAMPLE_TREE = {
    "Text": "DESKTOP",
    "Children": [
        {"Text": "Intel Core i5-12400", "Children": [
            {"Text": "Temperatures", "Children": [
                {"Text": "CPU Core #1", "Value": "40.0 °C"},
                {"Text": "CPU Package", "Value": "45,5 °C"},
            ]},
            {"Text": "Powers", "Children": [
                {"Text": "CPU Package", "Value": "27.7 W"},
                {"Text": "CPU Cores", "Value": "21.5 W"},
            ]},
        ]},
        {"Text": "NVIDIA GeForce RTX 3070", "Children": [
            {"Text": "Temperatures", "Children": [
                {"Text": "GPU Core", "Value": "78.5 °C"}
            ]},
            {"Text": "Powers", "Children": [
                {"Text": "GPU Power", "Value": "215.5 W"}
            ]},
        ]},
    ],
}


class MonitorTests(unittest.TestCase):
    def test_original_captured_packet(self):
        payload = build_report(Reading("CPU", 36, 4))
        self.assertEqual(len(payload), 64)
        self.assertEqual(payload[:8], bytes.fromhex("07 00 03 06 30 00 00 04"))
        self.assertEqual(payload[8:], bytes(56))

    def test_new_observed_packet_from_stress_capture(self):
        self.assertEqual(build_report(Reading("CPU", 48, 73))[:8],
                         bytes.fromhex("07 00 04 08 40 00 07 03"))
        self.assertEqual(build_report(Reading("CPU", 52, 57))[:8],
                         bytes.fromhex("07 00 05 02 50 00 05 07"))

    def test_legacy_packet(self):
        self.assertEqual(build_report(Reading("CPU", 42, 15), bar_mode="legacy")[:8],
                         bytes.fromhex("07 00 04 02 30 00 01 05"))

    def test_bar_decades(self):
        for temp, expected in [(29, 0x30), (33, 0x30), (39, 0x30),
                               (40, 0x40), (48, 0x40), (49, 0x40),
                               (50, 0x50), (54, 0x50), (60, 0x50),
                               (99, 0x50)]:
            self.assertEqual(build_report(Reading("CPU", temp, 15))[4], expected)

    def test_bar_invalid_mode(self):
        with self.assertRaises(MonitorError):
            build_report(Reading("CPU", 42, 15), bar_mode="unknown")

    def test_three_digit_watts(self):
        self.assertEqual(build_report(Reading("GPU0", 77, 220))[:8],
                         bytes.fromhex("07 00 07 07 50 02 02 00"))

    def test_out_of_range(self):
        for bad in [-1, 1000, float("nan")]:
            with self.assertRaises(MonitorError):
                build_report(Reading("GPU", 55, bad))

    def test_cpu_sensors_preferred(self):
        reading = select_cpu_reading(SAMPLE_TREE)
        self.assertEqual(reading.temperature_c, 45.5)
        self.assertEqual(reading.watts, 27.7)

    def test_no_gpu_cross_contamination(self):
        found = cpu_sensor_candidates(SAMPLE_TREE)
        self.assertEqual(len(found), 4)
        self.assertTrue(all("NVIDIA" not in path for _, path, _, _ in found))

    def test_missing_watts_errors(self):
        tree = {"Text": "Intel Core i5-12400", "Children": [
            {"Text": "Temperatures", "Children": [{"Text": "CPU Package", "Value": "41.0 °C"}]}
        ]}
        with self.assertRaises(MonitorError):
            select_cpu_reading(tree)


class FakeHidDevice:
    def __init__(self, result=64):
        self.result = result
        self.closed = False
        self.path = None
        self.sent = []

    def open_path(self, path):
        self.path = path

    def send_feature_report(self, packet):
        self.sent.append(packet)
        return self.result

    def error(self):
        return "Windows HID feature request denied"

    def close(self):
        self.closed = True


class DisplayTests(unittest.TestCase):
    @staticmethod
    def fake_hid(result=64):
        created = []

        def factory():
            device = FakeHidDevice(result=result)
            created.append(device)
            return device

        hid = SimpleNamespace(
            enumerate=lambda vid, pid: [{"usage_page": 0xFF01, "usage": 1,
                                         "interface_number": 1, "path": b"HID#Col07"}],
            device=factory,
        )
        return hid, created

    def test_persistent_handle(self):
        fake, created = self.fake_hid()
        with patch.dict("sys.modules", {"hid": fake}):
            with Display() as d:
                d.send(Reading("GPU0", 42, 19))
                d.send(Reading("GPU1", 36, 5))
                self.assertEqual(len(created), 1)
                self.assertFalse(created[0].closed)
        self.assertTrue(created[0].closed)
        self.assertEqual(len(created[0].sent), 2)

    def test_reopen_each_send(self):
        fake, created = self.fake_hid()
        with patch.dict("sys.modules", {"hid": fake}):
            with Display(reopen_each_send=True) as d:
                d.send(Reading("GPU0", 42, 19))
                d.send(Reading("GPU1", 36, 5))
        self.assertEqual(len(created), 2)
        self.assertTrue(all(item.closed for item in created))
        self.assertTrue(all(len(item.sent) == 1 for item in created))

    def test_detailed_error_and_close(self):
        fake, created = self.fake_hid(-1)
        with patch.dict("sys.modules", {"hid": fake}):
            with Display(reopen_each_send=True) as d:
                with self.assertRaisesRegex(MonitorError, r"HID: envio falhou \(-1/64 bytes\).+Windows HID feature request denied"):
                    d.send(Reading("GPU0", 42, 19))
        self.assertTrue(created[0].closed)


if __name__ == "__main__":
    unittest.main()
