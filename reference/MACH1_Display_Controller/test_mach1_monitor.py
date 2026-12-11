import unittest

from mach1_monitor import (Reading, MonitorError, build_report,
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

    def test_known_personalized_packet(self):
        self.assertEqual(build_report(Reading("CPU", 42, 15))[:8],
                         bytes.fromhex("07 00 04 02 30 00 01 05"))

    def test_three_digit_watts(self):
        self.assertEqual(build_report(Reading("GPU0", 77, 220))[:8],
                         bytes.fromhex("07 00 07 07 30 02 02 00"))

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


if __name__ == "__main__":
    unittest.main()
