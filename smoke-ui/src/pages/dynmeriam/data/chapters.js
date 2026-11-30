// Dynamic Meriam: chapters of Meriam & Kraige, Dynamics (Ninth Edition, Volume 2).
// Same problem shape as the Static Meriam chapters, so the shared pages and <AnswerCheck/> work unchanged.

import { animated as animBase } from '../animated.js'
import { problems as extra1 } from './extra/ch1.js'
import { animated as anim1 } from '../anim/ch1.js'
import { problems as extra2 } from './extra/ch2.js'
import { animated as anim2 } from '../anim/ch2.js'
import { problems as extra3 } from './extra/ch3.js'
import { animated as anim3 } from '../anim/ch3.js'
import { problems as extra4 } from './extra/ch4.js'
import { animated as anim4 } from '../anim/ch4.js'
import { problems as extra5 } from './extra/ch5.js'
import { animated as anim5 } from '../anim/ch5.js'
import { problems as extra6 } from './extra/ch6.js'
import { animated as anim6 } from '../anim/ch6.js'
import { problems as extra7 } from './extra/ch7.js'
import { animated as anim7 } from '../anim/ch7.js'
import { problems as extra8 } from './extra/ch8.js'
import { animated as anim8 } from '../anim/ch8.js'
const animated = { ...animBase, ...anim1, ...anim2, ...anim3, ...anim4, ...anim5, ...anim6, ...anim7, ...anim8 }
const extras = [extra1, extra2, extra3, extra4, extra5, extra6, extra7, extra8]

const P = (ch, n, title, statement, ask, value, tol, unit, label, hint) => ({
  id: `d${ch}-${n}`,
  label: `${ch}/${n}`,
  title,
  difficulty: 'Hard',
  statement,
  ask,
  answer: { type: 'single', value, tol, unit, label, hint },
})

export const chapters = [
  {
    id: 'ch1',
    number: 1,
    title: 'Introduction to Dynamics',
    subtitle: 'Newton\u2019s laws \u00B7 units \u00B7 gravitation',
    problems: [
      { ...P(1, 5, 'Gravitational force between two spheres',
        ['A titanium sphere of radius R and a copper sphere of radius 2R have their centres 6R apart, on a line at 35\u00B0 to the x-axis.', 'Take R = 40 mm, densities from Table D/1 and G = 6.674 \u00D7 10\u207B\u00B9\u00B9 N\u00B7m\u00B2/kg\u00B2.'],
        'Find the magnitude of the force the titanium sphere exerts on the copper sphere, in units of 10\u207B\u2078 N.',
        2.67, 0.02, '\u00D710\u207B\u2078 N', '|F|', 'Mass = density \u00D7 (4/3)\u03C0r\u00B3; then F = G m_c m_t / (6R)\u00B2.'),
        diagram: { figure: 'spheres' } },
      { ...P(1, 6, 'Altitude where weight is halved',
        ['Treat the earth as a sphere of radius R.'],
        'Find the altitude h above the north pole at which the weight is one-half its surface value. Give h/R.',
        0.414, 0.002, 'R', 'h/R', 'g = g\u2080 (R/(R+h))\u00B2; set g = g\u2080/2.'),
        diagram: { figure: 'earth', showPole: true, altitudeLabel: 'h' } },
      { ...P(1, 7, 'Weight of a woman on the rotating earth',
        ['A 60 kg woman stands on the earth\u2019s surface at latitude 35\u00B0.', 'Use Table D/1 and D/2 for the earth: mass 5.976 \u00D7 10\u00B2\u2074 kg, radius 6371 km, \u03C9 = 0.7292 \u00D7 10\u207B\u2074 rad/s.'],
        'Find her weight relative to the rotating earth, in newtons.',
        588, 1, 'N', 'W_rel', 'Absolute weight is GMm/R\u00B2; subtract the centripetal term m\u03C9\u00B2R cos\u00B2\u03BB.'),
        diagram: { figure: 'earth', latitude: 35 } },
      { ...P(1, 8, 'Weight of a passenger at orbital altitude',
        ['A shuttle orbits the earth at an altitude of 150 mi.', 'A passenger weighs 200 lb on the earth\u2019s surface at latitude 45\u00B0.'],
        'Find the passenger\u2019s weight W_h, in lb, at the orbital altitude.',
        186.0, 0.3, 'lb', 'W_h', 'W_h = m g_h, with m = 200 lb / g(45\u00B0) and g_h = g\u2080 (R/(R+h))\u00B2.'),
        diagram: { figure: 'earth', latitude: 45, orbitLabel: '150 mi' } },
      { ...P(1, 10, 'Angle of equal attraction on Jupiter\u2019s orbit',
        ['A particle lies on Jupiter\u2019s circular orbit about the sun, at angle \u03B8 measured at the sun from the sun\u2013Jupiter line.', 'Use Table D/2 for the masses of the sun and Jupiter.'],
        'Find \u03B8 at which the sun and Jupiter attract the particle equally, in degrees.',
        1.770, 0.01, '\u00B0', '\u03B8', 'The particle is at distance D from the sun and 2D sin(\u03B8/2) from Jupiter.'),
        diagram: { figure: 'jupiter' } },
      { ...P(1, 11, 'Sun force ratio on the moon, position A',
        ['The moon is at position A, on the side of the earth away from the sun.', 'Use Table D/2: sun mass 333 000 and earth mass; earth\u2013sun distance 149.6 \u00D7 10\u2076 km; earth\u2013moon distance 384 400 km.'],
        'Find the ratio R_A of the sun\u2019s force on the moon to the earth\u2019s force on the moon.',
        2.19, 0.01, '', 'R_A', 'R = (m_sun / m_earth)(r_EM / d_SM)\u00B2 with d_SM = 149.6 \u00D7 10\u2076 + 0.3844 \u00D7 10\u2076 km.'),
        diagram: { figure: 'sunEarthMoon', position: 'A' } },
      { ...P(1, '11b', 'Sun force ratio on the moon, position B',
        ['The moon is at position B, on the side of the earth facing the sun.', 'Use Table D/2: sun mass 333 000 and earth mass; earth\u2013sun distance 149.6 \u00D7 10\u2076 km; earth\u2013moon distance 384 400 km.'],
        'Find the ratio R_B of the sun\u2019s force on the moon to the earth\u2019s force on the moon.',
        2.21, 0.01, '', 'R_B', 'R = (m_sun / m_earth)(r_EM / d_SM)\u00B2 with d_SM = 149.6 \u00D7 10\u2076 - 0.3844 \u00D7 10\u2076 km.'),
        label: '1/11 (B)', diagram: { figure: 'sunEarthMoon', position: 'B' } },
    ],
  },
  {
    id: 'ch2',
    number: 2,
    title: 'Kinematics of Particles',
    subtitle: 'Rectilinear \u00B7 curvilinear \u00B7 relative motion',
    problems: [
      { ...P(2, 9, 'Second ball thrown to meet the first',
        ['Ball 1 is thrown straight up from ground level with v1 = 160 ft/s. Three seconds later, ball 2 is thrown straight up from ground level.', 'The two balls collide at an altitude of 300 ft. Use g = 32.2 ft/s\u00B2.'],
        'Find the launch speed v2 of ball 2, in ft/s.',
        139.0, 0.05, 'ft/s', 'v2', 'Ball 1 is at 300 ft at t = 2.51 s (rising) and t = 7.43 s (falling). Use the later time: ball 2 has been in the air 4.43 s, so solve 300 = v2 t \u2212 \u00BD g t\u00B2 with t = 4.43 s.'),
        diagram: { figure: 'projectileBalls' } },
      { ...P(2, 45, 'Times when the line of sight makes 30\u00B0',
        ['A projectile is fired straight up from A with a speed of 255 ft/s. Ignore aerodynamic drag; use g = 32.2 ft/s\u00B2.', 'Observer B is on the same level as A, 375 ft away. Measure the line of sight from B to the projectile.'],
        'Find the first time t1, in s, at which the line of sight is 30\u00B0 above the horizontal.',
        0.900, 0.0005, 's', 't1', 'The projectile must be 375 tan 30\u00B0 = 216.5 ft above A. Solve 255 t \u2212 \u00BD g t\u00B2 = 216.5 and take the smaller root.'),
        diagram: { figure: 'lineOfSight' } },
      { ...P(2, 50, 'Speed of a pin in two right-angle slots',
        ['Pin P slides in a horizontal slot in guide A and a vertical slot in guide B.', 'Its coordinates are x = 20 + t\u00B2/4 mm and y = 15 \u2212 t\u00B3/6 mm, with t in s.'],
        'Find the speed v of the pin at t = 2 s, in mm/s.',
        2.24, 0.005, 'mm/s', 'v', 'v_x = dx/dt, v_y = dy/dt, and v = \u221A(v_x\u00B2 + v_y\u00B2) at t = 2 s.'),
        diagram: { figure: 'slots' } },
      { ...P(2, 102, 'Cone spacing for a sinusoidal slalom',
        ['A car drives a slalom whose path is a sine curve, with cones L apart on the centre line. The path swings 3 m either side of the centre line.', 'The car travels at 80 km/h, and its lateral acceleration must not exceed 0.7g.'],
        'Find the cone spacing L, in m.',
        46.1, 0.05, 'm', 'L', 'Take y = 3 sin(\u03C0x/L). Its peak curvature is 3(\u03C0/L)\u00B2, and the lateral acceleration is v\u00B2 \u00D7 curvature = 0.7g with v = 22.2 m/s.'),
        diagram: { figure: 'slalom' } },
    ],
  },
  {
    id: 'ch3',
    number: 3,
    title: 'Kinetics of Particles',
    subtitle: 'Newton\u2019s second law \u00B7 work and energy \u00B7 impulse',
    problems: [
      { ...P(3, 1, 'Crate sliding to rest on a rough floor',
        ['A 50 kg crate slides along a floor with an initial speed of 6 m/s at x = 0.', 'The coefficient of kinetic friction is 0.40.'],
        'Find the time for the crate to come to rest, in s.',
        1.529, 0.002, 's', 't', 'Friction gives a = \u03BCk g, so t = v0 / a.'),
        diagram: { figure: 'crateFloor' } },
      { ...P(3, 2, 'Crate pulled up a rough 15\u00B0 incline',
        ['A 50 kg crate rests on a 15\u00B0 incline. The coefficients of friction are \u03BCs = 0.20 and \u03BCk = 0.15.', 'The crate is at rest when a force P = 300 N, parallel to the incline, pulls it up the slope.'],
        'Find the acceleration of the crate up the incline, in m/s\u00B2.',
        2.04, 0.01, 'm/s\u00B2', 'a', 'The crate slides, so kinetic friction acts down the slope: P \u2212 mg sin\u03B8 \u2212 \u03BCk mg cos\u03B8 = ma.'),
        diagram: { figure: 'crateIncline' } },
      { ...P(3, 15, 'Cart pulled by a cable up a 20\u00B0 incline',
        ['A 50 kg cart stands on a 20\u00B0 incline. Neglect all friction.', 'A worker pulls the cart with a tension T = 150 N in a cable inclined at 15\u00B0 to the slope.'],
        'Find the magnitude of the cart\u2019s acceleration, in m/s\u00B2, for T = 150 N.',
        0.457, 0.002, 'm/s\u00B2', 'a', 'Along the incline: mg sin\u03B8 \u2212 T cos15\u00B0 = ma.'),
        diagram: { figure: 'cartIncline' } },
    ],
  },
  {
    id: 'ch4',
    number: 4,
    title: 'Kinetics of Systems of Particles',
    subtitle: 'Mass flow \u00B7 impulse and momentum \u00B7 conservation',
    problems: [
      { ...P(4, 13, 'Power of an escalator with passengers and boys',
        ['An escalator at 30\u00B0 to the horizontal rises 20 ft in 40 s, so its steps move at 1 ft/s.', 'Ten standing passengers average 150 lb each. Three boys averaging 120 lb each run down at 2 ft/s relative to the steps.', 'The no-load power is 2.2 hp.'],
        'Find the power output P of the driving motor, in hp.',
        3.24, 0.01, 'hp', 'P', 'Passengers: 1500 lb \u00D7 1 ft/s \u00D7 sin30\u00B0 = 750 ft\u00B7lb/s. Boys: absolute speed 1 \u2212 2 = \u22121 ft/s, so 360 lb \u00D7 (\u22121) \u00D7 sin30\u00B0 = \u2212180 ft\u00B7lb/s. Total 570 ft\u00B7lb/s = 1.036 hp, plus 2.2 hp no-load.'),
        diagram: { figure: 'escalator' } },
      { ...P(4, 17, 'Final velocity after a boulder drops into a mine car',
        ['A 300 kg car moves right at 0.6 m/s and a 400 kg car moves left at 0.3 m/s on a horizontal track. They couple on impact.', 'A 100 kg boulder leaves a chute at 1.2 m/s, 30\u00B0 to the horizontal, moving in the direction of the 300 kg car, and lands in it.'],
        'Find the velocity v of the system after the boulder comes to rest relative to the car, in m/s, positive to the right.',
        0.205, 0.002, 'm/s', 'v', 'Conserve horizontal momentum: 300(0.6) \u2212 400(0.3) + 100(1.2 cos30\u00B0) = 800 v.'),
        diagram: { figure: 'mineCars' } },
    ],
  },
  {
    id: 'ch5',
    number: 5,
    title: 'Plane Kinematics of Rigid Bodies',
    subtitle: 'Relative velocity \u00B7 instantaneous centre \u00B7 relative acceleration',
    problems: [
      P(5, 1, 'Revolutions of a flywheel speeding up',
        ['A torque applied to a flywheel makes it accelerate uniformly from 300 rev/min to 900 rev/min in 6 s.'],
        'Find the number of revolutions N the wheel turns during this interval.',
        60, 0.1, 'rev', 'N', 'Average speed = (300 + 900)/2 = 600 rev/min, times 0.1 min.'),
      { ...P(5, 5, 'Radius of a small pulley carrying magnetic tape',
        ['Magnetic tape runs over light pulleys at constant speed v.', 'The acceleration of point A on the tape is 4/3 times that of point B. Pulley B has radius 4 in.'],
        'Find the radius r of the smaller pulley, in in.',
        3, 0.02, 'in.', 'r', 'On a constant-speed tape, a = v\u00B2/r for each point, so a_A/a_B = 4/r.'),
        diagram: { figure: 'tapePulleys' } },
      { ...P(5, 6, 'Revolutions during startup of a grinder',
        ['When switched on, a grinder accelerates uniformly from rest to 3450 rev/min in 6 s.'],
        'Find the number of revolutions N turned during startup.',
        172.5, 0.1, 'rev', 'N', 'Angular acceleration \u03B1 = \u03C9/t, and \u03B8 = \u00BD\u03C9t. Convert to revolutions.'),
        label: '5/6 (a)' },
      { ...P(5, '6b', 'Revolutions during shutdown of a grinder',
        ['The grinder coasts to rest in 32 s after it is switched off, from 3450 rev/min with uniform deceleration.'],
        'Find the number of revolutions N turned during shutdown.',
        920, 0.5, 'rev', 'N', '\u03B8 = \u03C9\u00B2/(2\u03B1) with \u03B1 = \u03C9/32 s, so \u03B8 = \u03C9 \u00D7 32 / 2.'),
        label: '5/6 (b)' },
    ],
  },
  {
    id: 'ch6',
    number: 6,
    title: 'Plane Kinetics of Rigid Bodies',
    subtitle: 'Fixed-axis rotation \u00B7 work and energy \u00B7 impulse and momentum',
    problems: [
      { ...P(6, 1, 'Roller force on a bar in an accelerating frame',
        ['A uniform 30 kg bar OB is hinged at O and held vertical by a roller at A. OA = 1 m and AB = 3 m.', 'The horizontal acceleration of the frame is a = 20 m/s\u00B2.'],
        'Find the force F_A on the roller, in N.',
        1200, 5, 'N', 'F_A', 'Moments about O: F_A (1 m) = m a (2 m), since the bar\u2019s mass centre is 2 m above O.'),
        diagram: { figure: 'barOnRoller' } },
      { ...P(6, 2, 'Acceleration with no peg force on a right-angle bar',
        ['A right-angle bar with equal 8 in legs weighs 6 lb and is hinged at C on the plate.', 'The bar is held by pegs A and B, and the plate accelerates to the right.'],
        'Find the acceleration a for which neither peg exerts a force on the bar, in multiples of g.',
        3, 0.01, 'g', 'a', 'Moments about C: gravity gives 3(4) + 3(8) = 36 lb\u00B7in; the inertia of the vertical leg gives 12a/g. Solve 36 = 12a/g.'),
        diagram: { figure: 'rightAngleBar' } },
    ],
  },
  {
    id: 'ch7',
    number: 7,
    title: 'Introduction to Three-Dimensional Dynamics of Rigid Bodies',
    subtitle: 'Angular momentum \u00B7 kinetic energy \u00B7 inertia about an axis',
    problems: [
      { ...P(7, 69, 'Bearing force from a disk imbalance',
        ['A 6 kg circular disk on a vertical shaft has its centre of mass 0.05 mm off the axis.', 'The disk rotates at 10 000 rev/min. The disk is 150 mm above bearing A, and bearing B is 200 mm below A.'],
        'Find the horizontal force supported by bearing A, in N.',
        575.7, 1, 'N', 'R_A', 'F = m e \u03C9\u00B2 = 329 N. Moments about B: F(350) = R_A(200), so R_A = 1.75F. Also R_B = 0.75F.'),
        diagram: { figure: 'diskImbalance' } },
    ],
  },
  {
    id: 'ch8',
    number: 8,
    title: 'Vibration and Time Response',
    subtitle: 'Free and damped vibration \u00B7 natural frequency',
    problems: [
      { ...P(8, 1, 'Spring constant from static deflection',
        ['A 3 kg collar is placed on the pan attached to the spring. The additional static deflection of the pan is 40 mm.'],
        'Determine the spring constant k, in N/m.',
        736, 2, 'N/m', 'k', 'At equilibrium, k \u03B4_st = mg.'),
        diagram: { spring: { orientation: 'vertical', kLabel: 'k', massLabel: '3 kg' } } },
      { ...P(8, 2, 'Natural frequency of a horizontal spring-mass system',
        ['A 64.4 lb block rests on a frictionless horizontal surface, attached to a spring of stiffness k = 24 lb/in.'],
        'Determine the natural frequency in Hz.',
        1.91, 0.02, 'Hz', 'f_n', '\u03C9_n = \u221A(k/m), with m = W/g and g = 386.4 in/s\u00B2.'),
        diagram: { spring: { orientation: 'horizontal', kLabel: 'k = 24 lb/in', massLabel: '64.4 lb', axisLabel: 'x' } } },
      { ...P(8, 3, 'Amplitude of a horizontal spring-mass system released from rest offset',
        ['The system of Problem 8/2 (64.4 lb block, k = 24 lb/in) is released at t = 0 from a position 2 in. to the left of equilibrium, with a velocity of 7 in/s to the right.'],
        'Determine the amplitude C of the motion, in in.',
        2.08, 0.01, 'in.', 'C', '\u03C9_n = 12 rad/s. C = \u221A(x\u2080\u00B2 + (v\u2080/\u03C9_n)\u00B2) with x\u2080 = 2 in. and v\u2080/\u03C9_n = 7/12 in.'),
        diagram: { spring: { orientation: 'horizontal', kLabel: 'k = 24 lb/in', massLabel: '64.4 lb', axisLabel: 'x' } } },
      { ...P(8, 4, 'Maximum speed of a vertical spring-mass system',
        ['A 2 kg cylinder hangs from a spring of stiffness k = 98 N/m.', 'It is displaced 100 mm downward from equilibrium and released from rest.'],
        'Find the maximum speed of the cylinder, in m/s.',
        0.7, 0.01, 'm/s', 'v_max', '\u03C9_n = \u221A(k/m), and v_max = \u03C9_n A.'),
        diagram: { spring: { orientation: 'vertical', kLabel: 'k = 98 N/m', massLabel: 'm = 2 kg', axisLabel: 'y', showEquilibrium: true } } },
      { ...P(8, 5, 'Position of a vertical spring-mass system at a given time',
        ['A 2 kg cylinder hangs from a spring of stiffness k = 98 N/m.', 'It is displaced 100 mm downward from equilibrium and released from rest at t = 0.'],
        'Find the position y at t = 3 s, measured downward from equilibrium, in mm.',
        -54.8, 0.5, 'mm', 'y', 'y = A cos(\u03C9_n t), with A = 100 mm and \u03C9_n = 7 rad/s.'),
        diagram: { spring: { orientation: 'vertical', kLabel: 'k = 98 N/m', massLabel: 'm = 2 kg', axisLabel: 'y', showEquilibrium: true } } },
    ],
  },
]

// Append the extra book problems (skipping ids already present).
chapters.forEach((ch, i) => {
  const have = new Set(ch.problems.map((p) => p.id))
  for (const p of extras[i]) if (!have.has(p.id)) ch.problems.push(p)
})

// Replace the static figure with an animated one where available.
for (const ch of chapters) {
  for (const p of ch.problems) {
    if (animated[p.id]) p.diagram = { animated: animated[p.id] }
  }
}
