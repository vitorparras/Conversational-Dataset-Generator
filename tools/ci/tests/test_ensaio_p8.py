"""Semente do ensaio da P8 de #1105: um teste das ferramentas que reprova."""

import unittest


class SeedTests(unittest.TestCase):
    def test_seed_fails(self) -> None:
        self.assertEqual(1, 2)
