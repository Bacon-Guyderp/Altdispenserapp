import pytest
from PIL import Image

from studio import library


@pytest.mark.parametrize("typed", ["", "  ", "../..", "///", "CON"])
def test_bad_names_are_refused(typed):
    with pytest.raises(ValueError):
        library.clean_name(typed)


def test_names_cannot_leave_the_data_folder(data):
    assert library.set_dir("../../etc/x").parent == data / "sets"


def test_captions_combine_phrase_and_details(filled_set):
    library.set_details(filled_set, "0002.png", " on a   beach ")
    assert [c for _, c in library.captions(filled_set)] == ["zorbo dog", "zorbo dog, on a beach", "zorbo dog"]


def test_removed_picture_number_is_not_given_old_details(filled_set, pictures):
    library.set_details(filled_set, "0003.png", "old")
    library.remove_image(filled_set, "0003.png")
    library.add_images(filled_set, pictures[:1])
    assert [c for _, c in library.captions(filled_set)] == ["zorbo dog"] * 3


def test_damaged_files_are_reported(filled_set, tmp_path):
    bad = tmp_path / "bad.jpg"
    bad.write_bytes(b"nope")
    assert library.add_images(filled_set, [str(bad)]) == (0, ["bad.jpg"])


def test_transparent_becomes_white_and_photos_are_turned_upright(filled_set, tmp_path):
    Image.new("RGBA", (40, 40), (255, 0, 0, 0)).save(tmp_path / "clear.png")
    exif = Image.Exif()
    exif[0x0112] = 6
    Image.new("RGB", (80, 40)).save(tmp_path / "turned.jpg", exif=exif)
    library.add_images(filled_set, [str(tmp_path / "clear.png"), str(tmp_path / "turned.jpg")])
    clear, turned = [Image.open(p) for p in library.set_images(filled_set)[-2:]]
    assert clear.getpixel((5, 5)) == (255, 255, 255)
    assert turned.size == (40, 80)


def test_iphone_photos(filled_set, tmp_path):
    pytest.importorskip("pillow_heif")
    Image.new("RGB", (64, 64), "red").save(tmp_path / "photo.heic")
    assert library.add_images(filled_set, [str(tmp_path / "photo.heic")]) == (1, [])


def test_same_style_name_is_numbered():
    assert library.new_style_dir("Dog").name == "Dog"
    assert library.new_style_dir("Dog").name == "Dog 2"
