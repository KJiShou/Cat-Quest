import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from validate_doc_punctuation import prose_lines


class MarkdownPunctuation(unittest.TestCase):
    def test_prose_in_both_languages(self):
        self.assertEqual(list(prose_lines(["Two; clauses", "两句；分开", "Finish."])), [1, 2])

    def test_commands_links_entities_and_fences(self):
        tick = chr(96)
        lines = ["Use " + tick + "cd x; go" + tick, "[a](path;a) &amp;",
                 tick * 4 + "sh", "cd a; b", tick * 3, "cd x; y", tick * 4,
                 "English; prose"]
        self.assertEqual(list(prose_lines(lines)), [8])
