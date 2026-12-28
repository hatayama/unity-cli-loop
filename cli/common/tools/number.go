package tools

import (
	"encoding/json"
	"fmt"
	"math"
	"math/big"
	"strconv"
)

// ParseNumber reads a number that JSON can carry and never changes its value: a whole number too large for a float64 to
// tell from its neighbors comes back as a *big.Int, any other number as a float64. Both are written to JSON as numbers.
func ParseNumber(text string) (any, error) {
	const exactBits = 53
	whole, isWhole := new(big.Int).SetString(text, 10)
	if isWhole && whole.BitLen() > exactBits {
		return whole, nil
	}

	number, err := strconv.ParseFloat(text, 64)
	if err != nil {
		return nil, err
	}
	if math.IsInf(number, 0) || math.IsNaN(number) {
		return nil, fmt.Errorf("%s is not a number that JSON can carry", text)
	}
	return number, nil
}

// exactNumber replaces the text of a number, as a decoder leaves it on request, by the number.
func exactNumber(value any) any {
	text, isNumber := value.(json.Number)
	if !isNumber {
		return value
	}
	number, err := ParseNumber(text.String())
	if err != nil {
		return value
	}
	return number
}
