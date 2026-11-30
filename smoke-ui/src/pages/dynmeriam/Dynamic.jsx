import Meriam from '../meriam/Meriam.jsx'
import { chapters } from './data/chapters.js'

// "Dynamic Meriam": the Static Meriam shell with the Dynamics chapters.
export default function Dynamic() {
  return (
    <Meriam
      base="/dynmeriam"
      list={chapters}
      title="Dynamic Meriam"
      subtitle="Meriam & Kraige · Dynamics, one problem at a time, chapter by chapter"
    />
  )
}
