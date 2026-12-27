mergeInto(LibraryManager.library, {
    OpenImagePicker: function () {
        var input = document.createElement("input");

        input.type = "file";
        input.accept = "image/png,image/jpeg";
        input.multiple = true;

        input.onchange = function () {
            var files = Array.from(input.files);
            var index = 0;

            function readNext() {
                if (index >= files.length) {
                    SendMessage(
                        "ImageUploadManager",
                        "OnUploadComplete"
                    );
                    return;
                }

                var file = files[index++];

                // Example file size limit: 10 MB
                if (file.size > 10 * 1024 * 1024) {
                    SendMessage(
                        "ImageUploadManager",
                        "OnImageError",
                        file.name + " exceeds 10 MB"
                    );
                    readNext();
                    return;
                }

                var reader = new FileReader();

                reader.onload = function (event) {
                    var bytes = new Uint8Array(event.target.result);

                    var ptr = _malloc(bytes.length);

                    HEAPU8.set(bytes, ptr);

                    SendMessage(
                        "ImageUploadManager",
                        "OnImageBytes",
                        JSON.stringify({
                            name: file.name,
                            pointer: ptr,
                            length: bytes.length
                        })
                    );

                    readNext();
                };

                reader.onerror = function () {
                    SendMessage(
                        "ImageUploadManager",
                        "OnImageError",
                        file.name
                    );

                    readNext();
                };

                reader.readAsArrayBuffer(file);
            }

            readNext();
        };

        input.click();
    },
	FreeImageBuffer: function (pointer) {
    	_free(pointer);
	}
});