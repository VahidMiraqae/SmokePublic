import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { CATEGORIES, convert, convertTemperature } from '../calc/units.js'

const TEMPERATURE = { C: 'Celsius (°C)', F: 'Fahrenheit (°F)', K: 'Kelvin (K)' }

const CATEGORY_OPTIONS = [
  ...Object.keys(CATEGORIES).map((c) => [c, c[0].toUpperCase() + c.slice(1)]),
  ['temperature', 'Temperature'],
]

function unitsFor(category) {
  return category === 'temperature' ? Object.keys(TEMPERATURE) : Object.keys(CATEGORIES[category].units)
}

export default function Units() {
  const form = useForm('units.convert', { category: 'length', from: 'in', to: 'mm', value: '1' })
  const { category, from, to } = form.vals
  const units = unitsFor(category)
  const value = form.n('value')

  // Changing the category resets the two unit choices to the first two units of that category.
  const changeCategory = (c) => {
    const list = unitsFor(c)
    form.set('category', c)
    form.set('from', list[0])
    form.set('to', list[1] ?? list[0])
  }

  let rows = []
  let message = ''
  if (!ok(value)) message = 'Enter a number to convert.'
  else {
    try {
      const result =
        category === 'temperature'
          ? convertTemperature({ value, from, to })
          : convert({ category, value, from, to })
      rows = [[`${value} ${from} in ${to}`, fmt(result), to]]
    } catch (e) {
      message = e.message
    }
  }

  const unitOptions = units.map((u) => [u, category === 'temperature' ? TEMPERATURE[u] : u])

  return (
    <Calc title="Unit converter" note="Common engineering units. Factors are exact or standard; values are shown to five significant figures.">
      <div className="eng-inputs">
        <Choice label="Quantity" value={category} onChange={changeCategory} options={CATEGORY_OPTIONS} />
        <Num form={form} name="value" label="Value" />
        <Choice label="From" value={from} onChange={(v) => form.set('from', v)} options={unitOptions} />
        <Choice label="To" value={to} onChange={(v) => form.set('to', v)} options={unitOptions} />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}
