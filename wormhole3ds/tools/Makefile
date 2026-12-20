# PC build of the converter and the headless tests (gcc or clang).
CC      ?= cc
CFLAGS  ?= -O2 -g -std=gnu99 -Wall -Wextra -Wno-format-truncation
CORE    := $(wildcard ../src/core/*.c)
BUILD   := build

all: $(BUILD)/whmconv $(BUILD)/sim_test

$(BUILD)/whmconv: whmconv.c $(CORE) $(wildcard ../src/core/*.h)
	@mkdir -p $(BUILD)
	$(CC) $(CFLAGS) -o $@ whmconv.c $(CORE) -lm

$(BUILD)/sim_test: ../tests/sim_test.c $(CORE) $(wildcard ../src/core/*.h)
	@mkdir -p $(BUILD)
	$(CC) $(CFLAGS) -fsanitize=address,undefined -o $@ ../tests/sim_test.c $(CORE) -lm

test: $(BUILD)/sim_test
	@rm -rf $(BUILD)/testdata && mkdir -p $(BUILD)/testdata
	python3 ../tests/make_testgame.py $(BUILD)/testdata
	$(BUILD)/sim_test $(BUILD)/testdata/testgame $(BUILD)/testdata

clean:
	rm -rf $(BUILD)

.PHONY: all test clean
