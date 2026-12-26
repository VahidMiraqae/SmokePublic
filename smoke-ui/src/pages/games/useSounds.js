import { useEffect, useRef, useState } from 'react'

const STORAGE_KEY = 'smoke-games-sound'
const MOVE = [330]
const CHALLENGE = [523, 659, 784]

let audio = null

/** Plays the notes one after another. Browsers stay silent until the player has clicked somewhere on the page. */
function play(notes) {
  audio ??= new AudioContext()
  if (audio.state === 'suspended') void audio.resume()
  notes.forEach((frequency, i) => {
    const start = audio.currentTime + i * 0.14
    const tone = audio.createOscillator()
    const volume = audio.createGain()
    tone.type = 'triangle'
    tone.frequency.value = frequency
    volume.gain.setValueAtTime(0.25, start)
    volume.gain.exponentialRampToValueAtTime(0.001, start + 0.22)
    tone.connect(volume).connect(audio.destination)
    tone.start(start)
    tone.stop(start + 0.25)
  })
}

/** Moves played so far in each game where it is the player's turn or the game has ended. */
const progress = (state) =>
  new Map([
    ...state.lanGames.map((g) => [g.id, { moves: g.moves, calls: g.myTurn || g.finished }]),
    ...(state.solo ? [[state.solo.id, { moves: state.solo.moves.length, calls: state.solo.turn === state.solo.myColor }]] : []),
    ...(state.soloBattle
      ? [[state.soloBattle.id, { moves: state.soloBattle.myShots.length + state.soloBattle.enemyShots.length, calls: state.soloBattle.myTurn }]]
      : []),
    ...(state.soloFour
      ? [[state.soloFour.id, { moves: state.soloFour.drops.length, calls: state.soloFour.drops.length % 2 === (state.soloFour.playsFirst ? 0 : 1) }]]
      : []),
  ])

/** Calls the player back to the page for challenges and opponents' moves. */
export function useSounds(state) {
  const [on, setOn] = useState(() => localStorage.getItem(STORAGE_KEY) !== 'off')
  const before = useRef(null)

  useEffect(() => {
    if (!state) return
    const previous = before.current
    const challenge = state.incoming[0]?.gameId
    const games = progress(state)
    before.current = { challenge, games }
    // Whatever was already there when the page opened is not news.
    if (!previous || !on) return
    const opponentMoved = [...games].some(([id, g]) => g.calls && g.moves > (previous.games.get(id)?.moves ?? g.moves))
    if (challenge && challenge !== previous.challenge) play(CHALLENGE)
    else if (opponentMoved) play(MOVE)
  }, [state, on])

  const toggle = () => {
    localStorage.setItem(STORAGE_KEY, on ? 'off' : 'on')
    setOn(!on)
    if (!on) play(MOVE)
  }
  return { on, toggle }
}
