import unittest

from verify_recruit_sites import overlaps_trigger, position_triggers, reachable, trigger_bounds


class RecruitSiteTests(unittest.TestCase):
    def test_dwarves_exit_has_no_actor_coordinates(self):
        form = [11, 5, 46, 12, 93, 93, 6, 6, 6, 6, 6]
        event = (" 0 EVENT_WK data\n 1 UInt16 x = 0\n 1 UInt16 y = 0\n 1 UInt16 flag1 = 0\n"
                 " 1 vector eventForm\n 0 int size = 11\n" +
                 "".join(f" 0 UInt8 data = {b}\n" for b in form) + " 1 vector eventCom\n")
        self.assertEqual(list(position_triggers(event)), [(0, (5, 93, 46, 93), True)])
        bounds = trigger_bounds(form)
        self.assertTrue(overlaps_trigger(bounds, 24, 93))
        self.assertTrue(overlaps_trigger(bounds, 4, 92))  # far corner of the 2x2 actor
        self.assertTrue(overlaps_trigger(bounds, 12, 90 + 2))  # southern talk square
        for x, y in ((24, 87), (15, 87)):
            for dx, dy in ((0, 0), (2, 0), (-2, 0), (0, 2), (0, -2)):
                self.assertFalse(overlaps_trigger(bounds, x + dx, y + dy))

    def test_strict_and_inclusive_ranges_intersect(self):
        self.assertEqual(trigger_bounds([1, 9, 29, 2, 6, 8, 6]), (10, 7, 28, 7))
        self.assertEqual(trigger_bounds([2, 55, 57, 6]), (0, 56, 255, 56))
        self.assertEqual(trigger_bounds([11, 1, 9, 1, 4, 15, 6]), (5, 0, 9, 255))
        self.assertIsNone(trigger_bounds([1, 6, 7, 6]))

    def test_decode_instructions_instead_of_operands_and_padding(self):
        self.assertIsNone(trigger_bounds([8, 11, 12, 4, 1, 5, 6, 11, 1, 9, 6]))
        self.assertEqual(trigger_bounds([8, 6, 1, 12, 30, 30, 6]), (0, 30, 255, 30))
        for invalid in ([], [0, 6], [11, 1], [12, 3, 5], [255, 6]):
            with self.assertRaises(ValueError):
                trigger_bounds(invalid)

    def test_paths_cannot_continue_beyond_an_automatic_transfer(self):
        def floor(x, y):
            return 0 <= x < 64 and 0 <= y < 48

        # Kwaba's original north exit. The area above it passes collision
        # checks but has no path from either entrance without changing rooms.
        seen = reachable([(31, 7), (31, 43)], floor, [(0, 6, 255, 6)])
        self.assertIn((33, 12), seen)
        self.assertNotIn((31, 6), seen)
        self.assertNotIn((32, 2), seen)
        self.assertNotIn((63, 47), seen)  # player footprint leaves the map


if __name__ == "__main__":
    unittest.main()
