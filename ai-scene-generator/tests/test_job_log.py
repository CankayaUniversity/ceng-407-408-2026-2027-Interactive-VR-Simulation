import unittest

from web import jobs


class JobLogTests(unittest.TestCase):
    def test_tags_and_progress_follow_the_english_pipeline_messages(self):
        job = jobs.Job.__new__(jobs.Job)
        job.progress = 0.0
        job.events = []
        job.emit = lambda kind, **data: job.events.append(data)
        for message, tag in [("Depth range: 0.50 m - 4.00 m", "DEPTH"), ("Mesh: 10 vertices, 5 triangles", "GEOMETRY"),
                             ("4 objects found: bed [furniture]", "OBJECTS"),
                             ("Translating the texts to Turkish...", "LANGUAGE"),
                             ("Low-poly scene is being modelled", "MODEL"),
                             ("Workplace Studio compatibility check: passed", "CHECK"),
                             ("Done (3.0 s).", "DONE"), ("something else", "WORKSHOP")]:
            self.assertEqual(jobs._tag(message), tag, message)
        for message, value in [("Photo: 640x400, 360° panorama", 0.08), ("Mesh: 1 vertices", 0.40), ("Done (1.0 s).", 0.97)]:
            jobs._bump(job, message)
            self.assertEqual(job.events[-1]["value"], value, message)


if __name__ == "__main__":
    unittest.main()
